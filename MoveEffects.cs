namespace CovertChess;

public partial class Renderer
{
    MoveAnimation animation, previousMove;
    float modelScale = 1, modelOpacity = 1, modelHeight, modelX, modelZ;
    public bool IsAnimating => animation != null;
    public MoveAnimation ActiveAnimation => animation;
    public Move? PreviousMove => previousMove?.Move;
    public string PreviousMoveLabel
    {
        get
        {
            if (previousMove == null) return "";
            string Square(Pos p) => $"{(char)('A' + p.Col)}{p.Row + 1}";
            var m = previousMove.Move;
            string route = previousMove.UsesPortal ? $"  ·  portal {Square(m.PortalEntry.Value)} → {Square(m.PortalExit.Value)}" : m.IsCastle ? "  ·  castling" : "";
            string capture = m.IsEnPassant ? "  ·  en passant" : previousMove.CapturedPiece.Type != PieceType.None ? "  ·  capture" : "";
            return $"Last move: {Square(m.From)} → {Square(m.To)}{route}{capture}";
        }
    }
    public void BeginMove(ChessGame before, Move move) => previousMove = animation = new MoveAnimation(before, move);
    public bool AdvanceAnimation(float seconds)
    {
        if (animation == null) return false;
        animation.Advance(seconds);
        if (!animation.IsComplete) return false;
        animation = null;
        return true;
    }
    public void ClearMoveEffects() { animation = null; previousMove = null; }

    void DrawAnimatedPiece(Piece piece, MoveAnimation.Pose pose, bool activeRing = true)
    {
        if (pose.Opacity <= .001f || pose.Scale <= .001f) return;
        float x = pose.Col - (COLS - 1) / 2f, z = pose.Row - (ROWS - 1) / 2f;
        if (piece.Type != PieceType.Infiltree)
            DrawShadow(x + .07f, z + .04f, .006f, .37f * pose.Scale, .31f * pose.Scale, .38f * pose.Opacity / (1 + pose.Height));
        modelScale = pose.Scale; modelOpacity = pose.Opacity; modelHeight = pose.Height; modelX = x; modelZ = z;
        bool translucent = pose.Opacity < .999f;
        if (translucent) { Gl.glEnable(Gl.GL_BLEND); Gl.glBlendFunc(Gl.GL_SRC_ALPHA, Gl.GL_ONE_MINUS_SRC_ALPHA); Gl.glDepthMask(0); }
        try
        {
            var color = SideColor(piece.Color); Material(color.red, color.green, color.blue);
            switch (piece.Type)
            {
                case PieceType.Pawn: DrawPawn(x, z); break;
                case PieceType.Rook: DrawRook(x, z); break;
                case PieceType.Knight: DrawKnight(x, z); break;
                case PieceType.Bishop: DrawBishop(x, z); break;
                case PieceType.Queen: DrawQueen(x, z); break;
                case PieceType.King: DrawKing(x, z); break;
                case PieceType.Infiltree: DrawInfiltreeRing(pose.Col, pose.Row, piece.Color, activeRing); break;
            }
        }
        finally
        {
            modelScale = modelOpacity = 1; modelHeight = 0;
            if (translucent) { Gl.glDepthMask(1); Gl.glDisable(Gl.GL_BLEND); }
        }
    }

    void DrawMoveAnimation(bool whitePortals, bool blackPortals)
    {
        if (animation == null) return;
        var m = animation.Move;
        if (animation.UsesPortal)
        {
            Gl.glEnable(Gl.GL_BLEND); Gl.glBlendFunc(Gl.GL_SRC_ALPHA, Gl.GL_ONE_MINUS_SRC_ALPHA); Gl.glDepthMask(0);
            float pulse = MathF.Sin(animation.Progress * MathF.PI);
            foreach (var portal in new[] { m.PortalEntry.Value, m.PortalExit.Value })
            {
                Gl.glColor4f(.40f, .86f, 1, .7f * pulse);
                DrawRing(portal.Col - 4.5f, portal.Row - 4.5f, .43f, .48f + .1f * pulse, 48, .065f);
                Gl.glColor4f(.48f, .88f, 1, .22f * pulse);
                DrawCircle(portal.Col - 4.5f, portal.Row - 4.5f, .35f, .014f, 48);
            }
            Gl.glDepthMask(1); Gl.glDisable(Gl.GL_BLEND);
        }
        if (animation.CapturedPiece.Type != PieceType.None) DrawAnimatedPiece(animation.CapturedPiece, animation.CapturePose());
        DrawAnimatedPiece(animation.MovingPiece, animation.MovingPose(), animation.MovingPiece.Color == Color.White ? whitePortals : blackPortals);
        if (m.IsCastle) DrawAnimatedPiece(new Piece { Type = PieceType.Rook, Color = animation.MovingPiece.Color }, animation.RookPose());
    }

    void DrawPreviousMove()
    {
        if (previousMove == null) return;
        var move = previousMove.Move;
        // Corners identify the departure; a continuous gold border identifies arrival.
        MarkSquare(move.From, false, false);
        MarkSquare(move.To, true, false);
        if (previousMove.UsesPortal)
        {
            foreach (var p in new[] { move.PortalEntry.Value, move.PortalExit.Value })
                if (!p.Equals(move.From) && !p.Equals(move.To)) MarkSquare(p, false, true);
        }
    }
    void MarkSquare(Pos square, bool destination, bool portal)
    {
        float x = square.Col - 4.5f, z = square.Row - 4.5f;
        if (portal) Gl.glColor3f(.38f, .78f, .90f);
        else Gl.glColor3f(destination ? 1f : .92f, destination ? .77f : .66f, .25f);
        void Strip(float x0, float z0, float x1, float z1)
        {
            V(x + x0, .012f, z + z0); V(x + x1, .012f, z + z0);
            V(x + x1, .012f, z + z1); V(x + x0, .012f, z + z1);
        }
        Gl.glBegin(Gl.GL_QUADS);
        if (destination)
        {
            Strip(-.48f, -.48f, .48f, -.43f); Strip(-.48f, .43f, .48f, .48f);
            Strip(-.48f, -.43f, -.43f, .43f); Strip(.43f, -.43f, .48f, .43f);
        }
        else
        {
            foreach (int dx in new[] { -1, 1 }) foreach (int dz in new[] { -1, 1 })
            {
                float left = dx < 0 ? -.48f : .25f, top = dz < 0 ? -.48f : .43f;
                Strip(left, top, left + .23f, top + .05f);
                left = dx < 0 ? -.48f : .43f; top = dz < 0 ? -.43f : .25f;
                Strip(left, top, left + .05f, top + .18f);
            }
        }
        Gl.glEnd();
    }
}
