namespace CovertChess;

/// <summary>Pure visual timeline; the rules commit exactly one move before playback.</summary>
public sealed class MoveAnimation
{
    public readonly record struct Pose(float Col, float Row, float Height = 0, float Scale = 1, float Opacity = 1);
    public Move Move { get; }
    public Piece MovingPiece { get; }
    public Piece CapturedPiece { get; }
    public Pos CaptureSquare { get; }
    public bool WhitePortalsBefore { get; }
    public bool BlackPortalsBefore { get; }
    public float Duration { get; }
    public float Elapsed { get; private set; }
    public float Progress => Math.Clamp(Elapsed / Duration, 0, 1);
    public bool IsComplete => Elapsed >= Duration;
    public bool UsesPortal => Move.IsPortal && Move.PortalEntry.HasValue && Move.PortalExit.HasValue;
    public bool IsKnightJump { get; }
    public Pos RookFrom => new(Move.To.Col > Move.From.Col ? 8 : 1, Move.From.Row);
    public Pos RookTo => new(Move.To.Col > Move.From.Col ? 6 : 4, Move.From.Row);

    public MoveAnimation(ChessGame before, Move move)
    {
        Move = move;
        MovingPiece = move.MovesInfiltree ? before.GetInfiltree(move.From.Col, move.From.Row) : before.GetOccupant(move.From.Col, move.From.Row);
        CaptureSquare = move.IsEnPassant ? new Pos(move.To.Col, move.From.Row) : move.To;
        CapturedPiece = move.MovesInfiltree ? Piece.Empty : before.GetOccupant(CaptureSquare.Col, CaptureSquare.Row);
        WhitePortalsBefore = before.ArePortalsActive(Color.White); BlackPortalsBefore = before.ArePortalsActive(Color.Black);
        int dc = Math.Abs(move.To.Col - move.From.Col), dr = Math.Abs(move.To.Row - move.From.Row);
        IsKnightJump = MovingPiece.Type == PieceType.Knight || (move.MovesInfiltree && dc * dr == 2);
        Duration = UsesPortal ? 1.15f : Math.Clamp(.32f + MathF.Sqrt(dc * dc + dr * dr) * .045f, .38f, .75f);
        if (move.IsCastle) Duration = .65f;
        if (CapturedPiece.Type != PieceType.None) Duration += .12f;
    }
    public void Advance(float seconds) => Elapsed = Math.Clamp(Elapsed + Math.Max(0, seconds), 0, Duration);
    static float Ease(float t) { t = Math.Clamp(t, 0, 1); return t * t * (3 - 2 * t); }
    static Pose Travel(Pos from, Pos to, float t, bool jump)
    {
        float e = Ease(t), lift = jump ? MathF.Sin(Math.Clamp(t, 0, 1) * MathF.PI) * .85f : 0;
        return new(from.Col + (to.Col - from.Col) * e, from.Row + (to.Row - from.Row) * e, lift);
    }
    public Pose MovingPose()
    {
        float t = Progress;
        if (!UsesPortal) return Travel(Move.From, Move.To, t, IsKnightJump);
        Pos entry = Move.PortalEntry.Value, exit = Move.PortalExit.Value;
        // Travel to entry, shrink into it, reappear at exit, then travel onward.
        // At the discontinuity the piece is fully invisible: no flight between rings.
        if (t < .28f) return Travel(Move.From, entry, t / .28f, IsKnightJump);
        if (t < .48f) { float s = 1 - Ease((t - .28f) / .20f); return new(entry.Col, entry.Row, 0, s, s); }
        if (t < .54f) return new(exit.Col, exit.Row, 0, 0, 0);
        if (t < .72f) { float s = Ease((t - .54f) / .18f); return new(exit.Col, exit.Row, 0, s, s); }
        return Travel(exit, Move.To, (t - .72f) / .28f, IsKnightJump);
    }
    public Pose RookPose() => Travel(RookFrom, RookTo, Progress, false) with { Height = 1.35f * MathF.Sin(Progress * MathF.PI) };
    public Pose CapturePose()
    {
        // Keep the victim visible until the attacker approaches, then lift and dissolve.
        float t = Ease((Progress - .66f) / .30f);
        return new(CaptureSquare.Col, CaptureSquare.Row, t * .45f, 1 - t * .8f, 1 - t);
    }
}
