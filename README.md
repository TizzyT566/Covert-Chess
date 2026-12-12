# Covert Chess

A 3D chess variant written in C# with SDL2 and fixed-function OpenGL — no game engine and no NuGet packages. Covert Chess adds **Infiltrees**: movable, non-capturing portal rings that extend piece movement and change how the board is controlled.

<p align="center">
  <img src="assets/game_board.png" alt="Covert Chess board — 10×10 grid with ivory and ink-blue pieces and corner Infiltree rings" width="820">
</p>

| | |
|---|---|
| **Board** | 10 × 10 |
| **Language** | C# / .NET 10 |
| **Graphics** | SDL2 window + fixed-function OpenGL (MSAA) |
| **Platform** | Windows x64 |
| **Modes** | Local two-player, or vs. AI (Easy / Medium / Hard) |

## What is this?

Covert Chess is a local two-player (or vs-AI) chess variant played on a 10×10 board. Each side controls **Infiltrees** — low hoops that lie flat on the board, starting in the four corners, two per side. An Infiltree moves like a queen *and* a knight, cannot capture or be captured, and doubles as a **teleport portal**: a piece that enters one of its own side's rings emerges from that side's paired ring and continues its move in the same direction.

That single mechanic pulls ordinary chess principles in new directions — king safety now has to account for portal relocation, a bishop can threaten from across the board, and disabling an enemy-occupied ring becomes a defensive resource.

<p align="center">
  <img src="assets/main_menu.png" alt="Covert Chess start menu with Play AI, Play Human, Options, and Exit" width="640">
</p>

## Gameplay

### The board

Defined by `ChessGame.BoardColumns` / `BoardRows` in [`Chess.cs`](Chess.cs):

- **10×10 grid.** White starts on row 0, Black on row 9.
- Back ranks use `R N B Q K B N R` in columns 1–8; each side has 10 pawns on rows 1 and 8.
- Four Infiltrees start in the corners at `(0,0)`, `(9,0)` for White and `(0,9)`, `(9,9)` for Black.
- Pawns promote to a queen by default; a caller of `MakeMove` can request a rook, bishop, or knight via `Move.Promotion`. The UI promotes to queen.

### Infiltrees

All portal logic lives in [`Chess.cs`](Chess.cs) (`InfiltreeMoves`, `TryPortalExit`, `TraceSlide`, `PawnPortal`):

- **Movement:** each Infiltree slides like a queen (unlimited horizontal, vertical, and diagonal rays) and also makes knight-style L-shaped jumps.
- **Non-capturing:** Infiltrees can neither capture nor be captured. Their own moves must end on an empty square, and sliding rays stop at blockers.
- **Portal pairs:** a side's two Infiltrees form a teleport pair. A piece that reaches its own portal gains additional moves from the paired portal, preserving the incoming direction. Sliding pieces continue as far as their normal range permits — the exit is not limited to a single square, and one traversal per move prevents portal cycles.
- **Starting on a portal:** a piece that begins its turn on its own Infiltree may choose *any* of its normal directions from the paired exit, regardless of how it arrived on a previous turn.
- **Disabling:** an enemy piece on either Infiltree disables the whole pair (`ArePortalsActive`). Any piece directly on an Infiltree — friendly or enemy — pins it in place; the top piece must move off first, and a ring cannot move out from underneath an occupant. An unoccupied ring in a disabled pair can still make its own queen/knight moves.
- **Separate layer:** Infiltrees are stored in a second `Piece[,]` grid beneath the pieces, so ordinary pieces may land on or pass over an occupied-or-empty ring without capturing or erasing it.

### Optional rules

All five default to **on** (`GameOptions` in [`ChessRules.cs`](ChessRules.cs)) and are toggleable from the in-game Options screen:

| Rule | Option | Behavior |
|------|--------|----------|
| **Castling** | `Castling` | Kings start in column 5. Neither piece may have moved and the intervening squares must be empty. The king cannot start in, pass through, or finish in check — including portal attacks. Rings stay put; castling never teleports. Capturing an original rook removes that right. |
| **En passant** | `EnPassant` | Only on the turn immediately after an ordinary two-square pawn advance. Cannot expose your king, including by reactivating a portal. Does not teleport. |
| **Threefold repetition** | `Repetition` | Automatic draw on the third occurrence. `PositionKey()` covers both board layers, side to move, castling rights, and only *legally available* en passant targets. |
| **50-move rule** | `FiftyMove` | Automatic draw once the half-move clock reaches 100 without a pawn move or capture. Infiltree moves count toward the clock. |
| **Insufficient material** | `InsufficientMaterial` | Draws bare kings, a lone bishop or knight, and same-color-bound bishops — but **only when no portal pair remains**, since an Infiltree pair makes even a bare king capable of mating. |

Checkmate takes precedence over the repetition and move-clock draws.

### AI opponents

Pick an opponent and your side from the AI setup screen, then start the game:

<p align="center">
  <img src="assets/challenge_ai.png" alt="Play against AI setup screen — difficulty selection (Easy, Medium, Hard) and side choice (White or Black)" width="640">
</p>

[`ChessAi.cs`](ChessAi.cs):

| Level | Search | Time budget |
|-------|--------|-------------|
| **Easy** | Varied one-ply choices (with mistakes) | — |
| **Medium** | Iterative deepening to 2 plies | 1.2 s |
| **Hard** | Iterative deepening to 4 plies + capture analysis | 3.5 s |

The AI plays the same legal moves, portals, and optional rules a human does. It searches a private snapshot on a worker task and is cancelled when you open the menu, restart, or start another game. Achieved depth depends on position complexity. You can play White or Black, and the camera starts facing your chosen side.

### Human vs. human

Each side remembers its own camera angle, elevation, and zoom (`Renderer.StartingCamera`), restored at the start of that player's turn. AI turns do not rotate the human's view.

## Controls

Handled in [`Program.cs`](Program.cs) and [`RulesOverlay.cs`](RulesOverlay.cs):

| Input | Action |
|-------|--------|
| Left-click | Select a piece, then click a highlighted destination to move |
| Right-drag | Orbit the camera |
| Mouse wheel | Zoom |
| **H** | Toggle the rules overlay (or click the `Rules [H]` button, upper-right) |
| Mouse wheel / **PgUp** / **PgDn** | Scroll the rules overlay |
| **Home** / **End** | Jump to the start / end of the rules |
| **R** | Restart with the same rules and clear the selection |
| **S** | Save `screenshot.png` |
| **Esc** | Close the rules overlay, else open the menu (`Menu` / `Resume game` / `Exit`) |

- The last move is marked with gold departure corners and a solid gold arrival border; portal routes additionally mark the used rings with blue corners. A bottom caption gives source/destination coordinates plus captures, castling, en passant, and portal entry/exit.
- The title bar shows whose turn it is, check, and the game result.
- Pieces glide with eased timing; knight moves and knight-style Infiltree moves arc above the board. Captured pieces lift, shrink, and fade near arrival.
- Portal travel follows the generated route: approach the entry, disappear into it, emerge at the exit, continue to the destination, with both rings pulsing.
- Rules are committed *before* visual playback — renderer effects never mutate the board. The next move, the AI search, and the camera handoff all wait for playback to finish; menus and the rules panel pause it.

## Build and run

Requires **Windows x64** and the **.NET 10 SDK**.

```powershell
dotnet build -c Release
.\bin\Release\net10.0-windows\CovertChess.exe
```

The x64 `SDL2.dll` in [`lib/`](lib/README-SDL.txt) is copied next to the executable automatically by [`CovertChess.csproj`](CovertChess.csproj) for both build and publish, so a clean clone needs no manual DLL copying.

A framework-dependent distribution:

```powershell
dotnet publish CovertChess.csproj -c Release -o bin/publish
```

The target machine needs the .NET 10 runtime.

### Environment variables

Read at startup in [`Program.cs`](Program.cs) — useful for automated screenshot runs:

| Variable | Effect |
|----------|--------|
| `COVERT_CHESS_SHOT=<path>` | Render 60 frames, save the PNG to that path, then exit |
| `COVERT_CHESS_SCREEN` | `game`, `options`, or `ai` — start on that screen instead of the main menu |
| `COVERT_CHESS_RULES=1` | Start a game *and* open the rules panel (implies `game`) |

Without these, the app opens on the start menu.

## Tests

Two standalone test projects live alongside the game and are **excluded from the published repository** by [`.gitignore`](.gitignore) — they are local development helpers, not part of the shipped build. If you clone the repo you will not have them; they are documented here for reference.

```powershell
dotnet run --project logictest
dotnet run --project rendertest
dotnet run --project rendertest -- --native
```

- **`logictest/`** — game regression tests: Infiltree movement, non-capture rules, stacked pieces, extended portal captures, standing portals, disabling/reactivation, pawn movement and attacks, optional rules, king safety, checkmate/stalemate, promotion, invalid moves, and reset state.
- **`rendertest/`** — projection/picking round trips, board framing, menu and overlay layout, native event layouts, and PNG CRC/decompression/pixel correctness.
- **`--native`** — adds a hidden SDL/OpenGL window pass that checks color readback, odd-width screenshot alignment, row order, restored GL state, error-free board drawing, and that MSAA actually smooths diagonal edges.

## Project structure

```
Chessomatic/
├── Chess.cs           # Game rules, stacked pieces, Infiltree portals
├── ChessRules.cs      # GameOptions, special moves, position history, draws, snapshots
├── ChessAi.cs         # Difficulty levels, bounded search, evaluation, cancellation
├── GameMenu.cs        # Main/AI-setup/Options screens, saved preferences, in-game status
├── Renderer.cs        # Board, pieces, camera, picking, screenshot capture
├── MoveAnimation.cs   # Deterministic move/capture/portal timelines and poses
├── MoveEffects.cs     # Animated pieces, portal pulses, previous-move markers
├── Program.cs         # Application lifecycle, input dispatch, game status
├── RulesOverlay.cs    # Toggle button, scrolling rules panel, modal input, layout
├── OverlayText.cs     # Cached antialiased text (GDI rasterization → GL textures)
├── Gl.cs              # OpenGL function constants and bindings
├── Sdl.cs             # SDL2 P/Invoke bindings, event and key constants
├── Mat4.cs            # 4×4 matrix construction and inversion
├── PngWriter.cs       # Self-contained RGB PNG encoder
├── lib/               # SDL2.dll + README-SDL.txt (license/notes)
├── logictest/         # Game logic regression tests (git-ignored, local dev only)
└── rendertest/        # Projection, picking, menu/overlay, PNG, native-render tests (git-ignored)
```

## Implementation notes

- **No dependencies.** Everything is hand-rolled: SDL2 and OpenGL are P/Invoke'd directly ([`Sdl.cs`](Sdl.cs), [`Gl.cs`](Gl.cs)), matrices are built in [`Mat4.cs`](Mat4.cs), and PNGs are encoded by [`PngWriter.cs`](PngWriter.cs). The only NuGet surface is the .NET SDK itself.
- **Fixed-function only.** The renderer uses legacy immediate-mode GL calls and resolves exported GL functions before querying driver extensions — querying during immediate-mode drawing produced `GL_INVALID_OPERATION`.
- **Antialiasing.** Requests 8× MSAA and falls back to 4×, 2×, or a plain framebuffer if the driver refuses ([`Sdl.cs`](Sdl.cs) `CreateGlWindow`). The startup console line reports what was granted.
- **Text.** Glyphs are rasterized with Windows GDI and uploaded as GL textures ([`OverlayText.cs`](OverlayText.cs)) — no font files or font packages needed.
- **Preferences** persist to `%LOCALAPPDATA%\CovertChess\options.json`, written atomically via a `.tmp` file ([`GameMenu.cs`](GameMenu.cs)).
- **Window** is 1280×800 by default and resizable; picking accounts for drawable vs. logical size on high-DPI displays.

## License

No license file is included in this repository yet.