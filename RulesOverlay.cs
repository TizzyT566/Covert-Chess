namespace CovertChess;

public sealed class RulesOverlay : IDisposable
{
    public readonly record struct Bounds(float X, float Y, float Width, float Height)
    {
        public bool Contains(float x, float y) => x >= X && x < X + Width && y >= Y && y < Y + Height;
    }

    static readonly (string heading, string body)[] Sections =
    {
        ("01  THE BOARD", "Play on a 10 × 10 board. White moves first; take turns moving one piece. Select a piece, then a highlighted destination. A capture removes the enemy piece on that square.\n\nThe previous move stays marked: gold corners show where it started and a solid gold border shows where it ended. The caption at the bottom names both squares and any capture or portal route; blue corners mark the rings used.\n\nPieces glide or hop to their destinations. Captured pieces fade away. Portal travelers shrink into one ring, emerge from the other, and continue their move. Wait for the animation to finish before selecting the next piece. Menus and this panel pause playback."),
        ("02  NORMAL PIECES", "Rook: any distance horizontally or vertically. Bishop: any distance diagonally. Queen: combines rook and bishop moves. Knight: an L-shaped jump (two squares, then one sideways). King: one square in any direction. Sliding pieces stop at blockers.\n\nPawns advance one square toward the enemy side, or two from their starting rank if clear. They capture one square diagonally forward. Reaching the far edge promotes a pawn to a queen."),
        ("03  THE INFILTREE", "Each side has two Infiltree rings. An unoccupied Infiltree moves like a queen or knight to an empty square. It cannot capture, cannot be captured, and cannot directly give check. Its color matches its side's pieces."),
        ("04  PASSING THROUGH A PORTAL", "A normal piece that reaches its own active Infiltree may continue from the other ring in the SAME incoming direction. Sliding pieces keep their full range until a blocker or capture. Knights keep their incoming L-shaped offset. Pawns keep forward-only advances and diagonal-only captures.\n\nOrdinary moves remain available. Enemy rings do not extend your movement."),
        ("05  STARTING ON A RING", "A friendly piece already sitting on an Infiltree may leave the other ring in ANY direction its normal movement allows. A bishop, for example, can choose any of the four diagonals from the exit.\n\nThe top piece can also move normally off its current square. The ring stays behind."),
        ("06  OCCUPIED RINGS", "Any piece directly on a ring pins that Infiltree in place. The top piece must move off before the ring can move again.\n\nAn enemy on either ring disables teleportation through BOTH rings of that pair; they dim but keep their side's color. The other Infiltree can still move like a queen or knight if it is unoccupied. Moving that free ring does not restore teleportation while the enemy remains on its partner.\n\nA friendly occupant does not disable the pair, but blocks other pieces from entering or emerging on its square. Vacating a ring frees it again."),
        ("07  KING SAFETY", "All moves must keep your king safe. Attacks through active portals count: a distant piece can defend a square through a ring. A king cannot capture a protected piece or move into check. Kings are never captured.\n\nCheckmate ends the game. Stalemate is a draw. Portal movement, occupation, and reactivation can change which squares are attacked."),
        ("08  OPTIONAL CHESS RULES", "All five options start enabled and can be changed in Options for new games.\n\nCastling: an unmoved king on its starting square moves two columns toward an unmoved starting rook, which moves next to it. The path must be clear and the king cannot start in, pass through, or finish in check, including portal attacks. Rings stay in place; castling never teleports.\n\nEn passant: immediately after a pawn's ordinary two-square advance, an adjacent enemy pawn may capture it diagonally on the square it passed over. This capture never teleports and must keep the king safe.\n\nThreefold repetition automatically draws when the same position occurs three times, including the turn, both board layers, castling rights, and legal en passant opportunities. The 50-move option automatically draws after 100 half-moves without a pawn move or capture; ring moves count. Checkmate takes precedence.\n\nInsufficient material draws proven dead positions: bare kings, a lone bishop or knight, or only bishops on the same square color. A side with an Infiltree pair prevents these shortcuts: even a bare king can mate through portals."),
        ("09  PLAY MODES & CONTROLS", "Play Human: two people share the board. Each side remembers its own camera angle and zoom, restored at the start of its turn.\n\nPlay AI: choose Easy, Medium, or Hard, then White or Black. The board starts facing your side. Easy plays with variety and mistakes; Medium looks ahead; Hard searches deeper and analyzes captures.\n\nLeft-click: select and move. Right-drag: orbit. Mouse wheel: zoom. R: restart with the same rules. S: save screenshot. H: toggle these rules. Esc: close rules or open the menu. Use Resume game to return, or Exit to quit.")
    };

    readonly Dictionary<(string, int, int, bool), OverlayText> textCache = new();
    readonly List<(OverlayText texture, float y, bool heading)> content = new();
    int width = 1280, height = 800, drawableWidth = 1280, drawableHeight = 800;
    float scale = 1, mouseX = -1, mouseY = -1;
    bool dirty = true;
    public bool IsOpen { get; private set; }
    public float ScrollOffset { get; private set; }
    public float MaxScroll { get; private set; }
    public Bounds ButtonBounds => new(width - 132, 16, 116, 40);
    public Bounds PanelBounds => new((width - Math.Min(800, width - 32)) / 2f, 72, Math.Min(800, width - 32), Math.Max(1, Math.Min(700, height - 88)));
    bool Compact => width < 600;
    float Padding => Compact ? 16 : 24;
    float HeaderHeight => Compact ? 56 : 88;
    public Bounds CloseBounds => new(PanelBounds.X + PanelBounds.Width - 48, PanelBounds.Y + 10, 36, 36);
    public Bounds BodyBounds => new(PanelBounds.X + Padding, PanelBounds.Y + HeaderHeight,
        Math.Max(1, PanelBounds.Width - Padding * 2 - 12), Math.Max(1, PanelBounds.Height - HeaderHeight - 40));

    public void SetViewport(int w, int h, int drawW, int drawH)
    {
        w = Math.Max(1, w); h = Math.Max(1, h); drawW = Math.Max(1, drawW); drawH = Math.Max(1, drawH);
        if (w == width && h == height && drawW == drawableWidth && drawH == drawableHeight) return;
        width = w; height = h; drawableWidth = drawW; drawableHeight = drawH;
        scale = (float)drawableWidth / width;
        dirty = true;
    }

    public void SetPointer(int x, int y) { mouseX = x; mouseY = y; }
    public void Toggle() { IsOpen = !IsOpen; if (IsOpen) ScrollOffset = 0; }
    public void Scroll(int wheel) => ScrollOffset = Math.Clamp(ScrollOffset - wheel * 64f, 0, MaxScroll);

    public bool HandleClick(int x, int y)
    {
        if (ButtonBounds.Contains(x, y)) { Toggle(); return true; }
        if (!IsOpen) return false;
        if (CloseBounds.Contains(x, y) || !PanelBounds.Contains(x, y)) IsOpen = false;
        return true; // No clicks reach the board while the modal is open.
    }

    public bool HandleKey(int key, bool repeat)
    {
        if (key == Sdl.KEY_H) { if (!repeat) Toggle(); return true; }
        if (!IsOpen) return false;
        if (key == Sdl.KEY_ESCAPE) IsOpen = false;
        else if (key == Sdl.KEY_PAGEDOWN) ScrollOffset = Math.Min(MaxScroll, ScrollOffset + BodyBounds.Height * 0.85f);
        else if (key == Sdl.KEY_PAGEUP) ScrollOffset = Math.Max(0, ScrollOffset - BodyBounds.Height * 0.85f);
        else if (key == Sdl.KEY_HOME) ScrollOffset = 0;
        else if (key == Sdl.KEY_END) ScrollOffset = MaxScroll;
        return key != Sdl.KEY_S; // Screenshots remain available; reset/game input is blocked.
    }

    OverlayText Text(string value, float maxWidth, int fontSize, bool bold = false)
    {
        var key = (value, Math.Max(1, (int)MathF.Ceiling(maxWidth * scale)), Math.Max(1, (int)MathF.Round(fontSize * scale)), bold);
        if (!textCache.TryGetValue(key, out var texture))
            textCache[key] = texture = new OverlayText(value, key.Item2, key.Item3, bold);
        return texture;
    }

    void Prepare()
    {
        if (!dirty) return;
        DisposeTextures();
        float y = 0;
        foreach (var section in Sections)
        {
            var heading = Text(section.heading, BodyBounds.Width, Compact ? 17 : 19, true);
            content.Add((heading, y, true)); y += heading.Height / scale + 7;
            var body = Text(section.body, BodyBounds.Width, Compact ? 16 : 18);
            content.Add((body, y, false)); y += body.Height / scale + 25;
        }
        MaxScroll = Math.Max(0, y - 15 - BodyBounds.Height);
        ScrollOffset = Math.Clamp(ScrollOffset, 0, MaxScroll);
        dirty = false;
    }

    public void Draw()
    {
        Prepare();
        Gl.glDisable(Gl.GL_DEPTH_TEST);
        Gl.glDepthMask(0);
        Gl.glEnable(Gl.GL_BLEND);
        Gl.glBlendFunc(Gl.GL_SRC_ALPHA, Gl.GL_ONE_MINUS_SRC_ALPHA);
        try
        {
            if (IsOpen)
            {
                Rect(new(0, 0, width, height), 0.01f, 0.02f, 0.03f, 0.72f);
                var panel = PanelBounds;
                Rect(new(panel.X + 6, panel.Y + 7, panel.Width, panel.Height), 0, 0, 0, 0.35f);
                Rect(panel, 0.28f, 0.37f, 0.45f);
                Rect(new(panel.X + 1, panel.Y + 1, panel.Width - 2, panel.Height - 2), 0.065f, 0.09f, 0.12f);
                Label("How to play", panel.X + Padding, panel.Y + 12, panel.Width - 80, Compact ? 24 : 30, true, 0.98f, 0.96f, 0.90f);
                if (!Compact) Label("10 × 10 chess  ·  Infiltree portals", panel.X + Padding, panel.Y + 51, panel.Width - 80, 16, false, 0.62f, 0.75f, 0.84f);
                var close = CloseBounds;
                Rect(close, close.Contains(mouseX, mouseY) ? 0.25f : 0.13f, 0.20f, 0.27f);
                Label("×", close.X + 9, close.Y + 1, 28, 26, false, 0.95f, 0.96f, 0.98f);
                Rect(new(panel.X + Padding, BodyBounds.Y - 8, panel.Width - Padding * 2, 1), 0.22f, 0.30f, 0.37f);

                var body = BodyBounds;
                Gl.glEnable(Gl.GL_SCISSOR_TEST);
                float scaleY = (float)drawableHeight / height;
                Gl.glScissor((int)(body.X * scale), (int)(drawableHeight - (body.Y + body.Height) * scaleY),
                    (int)MathF.Ceiling(body.Width * scale), (int)MathF.Ceiling(body.Height * scaleY));
                foreach (var line in content)
                {
                    float y = body.Y + line.y - ScrollOffset;
                    if (y + line.texture.Height / scale < body.Y || y > body.Y + body.Height) continue;
                    line.texture.Draw(body.X, y, scale, width, height,
                        line.heading ? 0.89f : 0.83f, line.heading ? 0.73f : 0.87f, line.heading ? 0.49f : 0.90f);
                }
                Gl.glDisable(Gl.GL_SCISSOR_TEST);
                if (MaxScroll > 0)
                {
                    float thumb = Math.Max(20, body.Height * body.Height / (body.Height + MaxScroll));
                    Rect(new(body.X + body.Width + 8, body.Y, 3, body.Height), 0.15f, 0.22f, 0.28f);
                    Rect(new(body.X + body.Width + 8, body.Y + ScrollOffset / MaxScroll * (body.Height - thumb), 3, thumb), 0.60f, 0.74f, 0.83f);
                }
                Label(Compact ? "Scroll · Esc to close" : "Scroll or Page Up / Down to read more  ·  Esc to close", panel.X + Padding,
                    panel.Y + panel.Height - 29, panel.Width - Padding * 2, Compact ? 13 : 14, false, 0.58f, 0.69f, 0.77f);
            }
            var button = ButtonBounds;
            bool hover = button.Contains(mouseX, mouseY);
            Rect(button, 0.42f, 0.56f, 0.66f);
            Rect(new(button.X + 1, button.Y + 1, button.Width - 2, button.Height - 2), hover || IsOpen ? 0.22f : 0.11f, hover || IsOpen ? 0.31f : 0.18f, hover || IsOpen ? 0.39f : 0.24f);
            Label(IsOpen ? "Close rules" : "Rules  [H]", button.X + 15, button.Y + 8, button.Width - 20, 17, true, 0.98f, 0.96f, 0.91f);
        }
        finally
        {
            Gl.glDisable(Gl.GL_SCISSOR_TEST);
            Gl.glDisable(Gl.GL_TEXTURE_2D);
            Gl.glDisable(Gl.GL_BLEND);
            Gl.glDepthMask(1);
            Gl.glEnable(Gl.GL_DEPTH_TEST);
        }
    }

    void Label(string value, float x, float y, float maxWidth, int size, bool bold, float r, float g, float b) =>
        Text(value, maxWidth, size, bold).Draw(x, y, scale, width, height, r, g, b);

    void Rect(Bounds bounds, float r, float g, float b, float alpha = 1)
    {
        Gl.glColor4f(r, g, b, alpha);
        float x0 = 2 * bounds.X / width - 1, x1 = 2 * (bounds.X + bounds.Width) / width - 1;
        float y0 = 1 - 2 * bounds.Y / height, y1 = 1 - 2 * (bounds.Y + bounds.Height) / height;
        Gl.glBegin(Gl.GL_QUADS);
        Gl.glVertex3f(x0, y0, 0); Gl.glVertex3f(x1, y0, 0);
        Gl.glVertex3f(x1, y1, 0); Gl.glVertex3f(x0, y1, 0);
        Gl.glEnd();
    }

    void DisposeTextures()
    {
        foreach (var text in textCache.Values) text.Dispose();
        textCache.Clear(); content.Clear();
    }
    public void Dispose() => DisposeTextures();
}
