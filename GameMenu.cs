using System.Text.Json;

namespace CovertChess;

public enum MenuScreen { Main, AiSetup, Options, Playing }
public enum MenuAction { None, PlayHuman, PlayAi, Resume, Exit }

public sealed class GameMenu : IDisposable
{
    public MenuScreen Screen { get; set; } = MenuScreen.Main;
    public GameOptions Options { get; private set; } = new();
    public AiDifficulty Difficulty { get; private set; } = AiDifficulty.Medium;
    public Color HumanSide { get; private set; } = Color.White;
    public bool HasGame { get; set; }
    public bool IsOpen => Screen != MenuScreen.Playing;
    public string Notice { get; private set; } = "";
    int width = 1280, height = 800, drawWidth = 1280, drawHeight = 800;
    float mouseX = -1, mouseY = -1;
    readonly Dictionary<(string, int, int, bool), OverlayText> textures = new();
    bool dirty;
    float UiScale => Math.Min(width / 1280f, height / 800f);
    float OffsetX => (width - 1280 * UiScale) / 2;
    float OffsetY => (height - 800 * UiScale) / 2;
    float PixelScale => (float)drawWidth / width;

    public void SetViewport(int w, int h, int dw, int dh)
    {
        if (width == w && height == h && drawWidth == dw && drawHeight == dh) return;
        width = Math.Max(1, w); height = Math.Max(1, h); drawWidth = Math.Max(1, dw); drawHeight = Math.Max(1, dh); dirty = true;
    }
    public void SetPointer(int x, int y) { mouseX = (x - OffsetX) / UiScale; mouseY = (y - OffsetY) / UiScale; }
    static RulesOverlay.Bounds Box(float x, float y, float w = 500, float h = 52) => new(x, y, w, h);
    public RulesOverlay.Bounds ButtonBounds(string id)
    {
        var b = Buttons().First(x => x.id == id).bounds;
        return new(b.X * UiScale + OffsetX, b.Y * UiScale + OffsetY, b.Width * UiScale, b.Height * UiScale);
    }
    IEnumerable<(string id, string text, RulesOverlay.Bounds bounds, bool selected)> Buttons()
    {
        if (Screen == MenuScreen.Playing)
        { yield return ("menu", "Menu  [Esc]", Box(16, 16, 136, 40), false); yield break; }
        if (Screen == MenuScreen.Main)
        {
            if (HasGame) yield return ("resume", "Resume game", Box(390, 240), true);
            yield return ("ai", "Play AI", Box(390, HasGame ? 304 : 270), !HasGame);
            yield return ("human", "Play Human", Box(390, HasGame ? 368 : 338), false);
            yield return ("options", "Options", Box(390, HasGame ? 432 : 406), false);
            yield return ("exit", "Exit", Box(390, HasGame ? 496 : 474), false);
        }
        else if (Screen == MenuScreen.AiSetup)
        {
            for (int i = 0; i < 3; i++) yield return ($"level{i}", ((AiDifficulty)i).ToString(), Box(390 + i * 172, 280, 156), Difficulty == (AiDifficulty)i);
            yield return ("white", "Play as White", Box(390, 405, 242), HumanSide == Color.White);
            yield return ("black", "Play as Black", Box(648, 405, 242), HumanSide == Color.Black);
            yield return ("start", "Start game", Box(390, 492), true);
            yield return ("back", "Back", Box(390, 558), false);
        }
        else if (Screen == MenuScreen.Options)
        {
            var names = new[] { "Castling", "En passant", "Threefold repetition draw", "50-move draw", "Insufficient-material draw" };
            var values = new[] { Options.Castling, Options.EnPassant, Options.Repetition, Options.FiftyMove, Options.InsufficientMaterial };
            for (int i = 0; i < names.Length; i++) yield return ($"option{i}", $"{(values[i] ? "ON" : "OFF")}     {names[i]}", Box(390, 232 + i * 61), values[i]);
            yield return ("back", "Back", Box(390, 558), false);
        }
    }

    public MenuAction HandleClick(int x, int y)
    {
        SetPointer(x, y);
        string id = Buttons().FirstOrDefault(b => b.bounds.Contains(mouseX, mouseY)).id;
        switch (id)
        {
            case "menu": Screen = MenuScreen.Main; break;
            case "resume": Screen = MenuScreen.Playing; return MenuAction.Resume;
            case "ai": Screen = MenuScreen.AiSetup; break;
            case "human": Screen = MenuScreen.Playing; HasGame = true; return MenuAction.PlayHuman;
            case "options": Screen = MenuScreen.Options; break;
            case "exit": return MenuAction.Exit;
            case "back": Screen = MenuScreen.Main; break;
            case "white": HumanSide = Color.White; break;
            case "black": HumanSide = Color.Black; break;
            case "start": Screen = MenuScreen.Playing; HasGame = true; return MenuAction.PlayAi;
            case "level0": Difficulty = AiDifficulty.Easy; break;
            case "level1": Difficulty = AiDifficulty.Medium; break;
            case "level2": Difficulty = AiDifficulty.Hard; break;
            case "option0": Options = Options with { Castling = !Options.Castling }; SaveSettings(); break;
            case "option1": Options = Options with { EnPassant = !Options.EnPassant }; SaveSettings(); break;
            case "option2": Options = Options with { Repetition = !Options.Repetition }; SaveSettings(); break;
            case "option3": Options = Options with { FiftyMove = !Options.FiftyMove }; SaveSettings(); break;
            case "option4": Options = Options with { InsufficientMaterial = !Options.InsufficientMaterial }; SaveSettings(); break;
        }
        return MenuAction.None;
    }

    // Tests can omit persistence; the app enables it after loading its local preferences.
    string settingsPath;
    public void LoadSettings()
    {
        settingsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CovertChess", "options.json");
        try { if (File.Exists(settingsPath)) Options = JsonSerializer.Deserialize<GameOptions>(File.ReadAllText(settingsPath)) ?? new(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        { Notice = "Could not read saved options; using defaults."; }
    }
    void SaveSettings()
    {
        if (settingsPath == null) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(settingsPath));
            File.WriteAllText(settingsPath + ".tmp", JsonSerializer.Serialize(Options));
            File.Move(settingsPath + ".tmp", settingsPath, true); Notice = "";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { Notice = "Options apply now; could not save them for next time."; }
    }

    public void Escape()
    {
        if (Screen == MenuScreen.Playing) Screen = MenuScreen.Main;
        else if (Screen == MenuScreen.Main && HasGame) Screen = MenuScreen.Playing;
        else Screen = MenuScreen.Main;
    }

    public void Draw(string status, string previousMove = "")
    {
        if (dirty) { Dispose(); dirty = false; }
        Gl.glDisable(Gl.GL_DEPTH_TEST); Gl.glDepthMask(0);
        Gl.glEnable(Gl.GL_BLEND); Gl.glBlendFunc(Gl.GL_SRC_ALPHA, Gl.GL_ONE_MINUS_SRC_ALPHA);
        try
        {
            if (IsOpen)
            {
                // Full-screen tint preserves the board as a backdrop.
                Gl.glColor4f(.015f, .025f, .04f, .84f);
                Gl.glBegin(Gl.GL_QUADS);
                Gl.glVertex3f(-1, -1, 0); Gl.glVertex3f(1, -1, 0); Gl.glVertex3f(1, 1, 0); Gl.glVertex3f(-1, 1, 0); Gl.glEnd();
                Rect(Box(350, 110, 580, 565), .28f, .38f, .46f);
                Rect(Box(351, 111, 578, 563), .055f, .08f, .11f);
                Label(Screen == MenuScreen.Main ? "COVERT CHESS" : Screen == MenuScreen.AiSetup ? "Play against AI" : "Game options", 390, 143, 500, 36, true, .97f, .94f, .86f);
                Label(Screen == MenuScreen.Main ? "10 × 10 chess. A new way through." : Screen == MenuScreen.AiSetup ? "Choose your opponent and your side." : "All enabled by default. Changes apply to new games.", 390, 194, 500, 17, false, .64f, .76f, .84f);
                if (Screen == MenuScreen.AiSetup)
                {
                    Label("DIFFICULTY", 390, 247, 500, 16, true, .85f, .71f, .47f);
                    Label(Difficulty switch { AiDifficulty.Easy => "Relaxed play with occasional mistakes.", AiDifficulty.Medium => "Looks ahead and weighs material and position.", _ => "Deeper search with extra capture analysis." }, 390, 344, 500, 16, false, .75f, .82f, .87f);
                }
                Label(Notice.Length > 0 ? Notice : Screen == MenuScreen.Options ? "Portal positions are considered before material draws." : "Infiltree portals  ·  Your next move changes the board", 390, 635, 500, 14, false, .59f, .69f, .77f);
            }
            else
            {
                Rect(Box(169, 16, 855, 40), .045f, .07f, .10f, .92f);
                Label(status, 183, 24, 825, 18, true, .94f, .94f, .90f);
                if (previousMove.Length > 0)
                {
                    Rect(Box(16, 748, 900, 36), .045f, .07f, .10f, .92f);
                    Label(previousMove, 30, 755, 874, 17, true, 1f, .80f, .40f);
                }
            }
            foreach (var b in Buttons())
            {
                bool hover = b.bounds.Contains(mouseX, mouseY);
                Rect(b.bounds, b.selected ? .64f : .30f, b.selected ? .53f : .41f, b.selected ? .33f : .50f);
                var inner = new RulesOverlay.Bounds(b.bounds.X + 1, b.bounds.Y + 1, b.bounds.Width - 2, b.bounds.Height - 2);
                Rect(inner, hover ? .23f : b.selected ? .18f : .10f, hover ? .32f : b.selected ? .26f : .17f, hover ? .40f : b.selected ? .32f : .23f);
                Label(b.text, b.bounds.X + 18, b.bounds.Y + 10, b.bounds.Width - 28, IsOpen ? 21 : 17, true, .96f, .95f, .90f);
            }
        }
        finally { Gl.glDisable(Gl.GL_TEXTURE_2D); Gl.glDisable(Gl.GL_BLEND); Gl.glDepthMask(1); Gl.glEnable(Gl.GL_DEPTH_TEST); }
    }

    void Label(string text, float x, float y, float maxWidth, int size, bool bold, float r, float g, float b)
    {
        var key = (text, Math.Max(1, (int)(maxWidth * UiScale * PixelScale)), Math.Max(1, (int)(size * UiScale * PixelScale)), bold);
        if (!textures.TryGetValue(key, out var texture)) textures[key] = texture = new OverlayText(text, key.Item2, key.Item3, bold);
        texture.Draw(x * UiScale + OffsetX, y * UiScale + OffsetY, PixelScale, width, height, r, g, b);
    }
    void Rect(RulesOverlay.Bounds box, float r, float g, float b, float a = 1)
    {
        float x0 = 2 * (box.X * UiScale + OffsetX) / width - 1, x1 = 2 * ((box.X + box.Width) * UiScale + OffsetX) / width - 1;
        float y0 = 1 - 2 * (box.Y * UiScale + OffsetY) / height, y1 = 1 - 2 * ((box.Y + box.Height) * UiScale + OffsetY) / height;
        Gl.glColor4f(r, g, b, a); Gl.glBegin(Gl.GL_QUADS);
        Gl.glVertex3f(x0, y0, 0); Gl.glVertex3f(x1, y0, 0); Gl.glVertex3f(x1, y1, 0); Gl.glVertex3f(x0, y1, 0); Gl.glEnd();
    }
    public void Dispose() { foreach (var texture in textures.Values) texture.Dispose(); textures.Clear(); }
}
