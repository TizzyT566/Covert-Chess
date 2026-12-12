using System.Diagnostics;

namespace CovertChess;

public enum AiDifficulty { Easy, Medium, Hard }

public sealed class ChessAi
{
    const int Mate = 100000;
    readonly Random random;
    Stopwatch watch;
    CancellationToken cancellation;
    int timeLimit;
    public int CompletedDepth { get; private set; }
    public int Nodes { get; private set; }
    sealed class SearchExpired : Exception { }

    public ChessAi(int? seed = null) { random = seed.HasValue ? new Random(seed.Value) : new Random(); }

    public Move? ChooseMove(ChessGame position, AiDifficulty difficulty, CancellationToken token = default)
    {
        // Search owns every board it mutates. The UI can keep rendering its live board.
        var game = position.Clone();
        cancellation = token; watch = Stopwatch.StartNew(); CompletedDepth = 0; Nodes = 0;
        timeLimit = difficulty == AiDifficulty.Hard ? 3500 : 1200;
        token.ThrowIfCancellationRequested();
        if (game.GameOver) return null;
        var moves = SearchMoves(game);
        if (moves.Count == 0 || game.DrawReason() != null) return null;
        if (difficulty == AiDifficulty.Easy)
        {
            // One-ply material/position assessment with deliberate variety and mistakes.
            var ranked = moves.Select(move =>
            {
                token.ThrowIfCancellationRequested();
                var child = game.Clone(); child.ApplyLegalMove(move);
                return (move, score: -Evaluate(child) + random.Next(-180, 181));
            }).OrderByDescending(x => x.score).Take(4).ToArray();
            CompletedDepth = 1;
            return ranked[random.Next(ranked.Length)].move;
        }
        Move best = moves[0];
        for (int depth = 1; depth <= (difficulty == AiDifficulty.Hard ? 4 : 2); depth++)
        {
            int bestScore = -Mate * 2, alpha = -Mate * 2;
            Move iterationBest = best;
            try
            {
                // Previous iteration's principal move first improves alpha-beta pruning.
                var ordered = moves.OrderByDescending(m => SameMove(m, best) ? int.MaxValue : OrderScore(game, m));
                foreach (var move in ordered)
                {
                    CheckTime();
                    var child = game.Clone(); child.ApplyLegalMove(move);
                    int score = -Search(child, depth - 1, -Mate * 2, -alpha, 1, difficulty == AiDifficulty.Hard ? 2 : 0);
                    if (score > bestScore) { bestScore = score; iterationBest = move; }
                    alpha = Math.Max(alpha, score);
                    // Keep a useful partial first iteration if an unusually complex position times out.
                    if (depth == 1) best = iterationBest;
                }
                best = iterationBest; CompletedDepth = depth;
                if (Math.Abs(bestScore) > Mate - 100) break;
            }
            catch (SearchExpired) { break; }
        }
        token.ThrowIfCancellationRequested();
        return best;
    }

    void CheckTime()
    {
        cancellation.ThrowIfCancellationRequested();
        if (watch.ElapsedMilliseconds >= timeLimit) throw new SearchExpired();
    }
    static bool SameMove(Move a, Move b) => a.From.Equals(b.From) && a.To.Equals(b.To) && a.MovesInfiltree == b.MovesInfiltree && a.Promotion == b.Promotion;

    int Search(ChessGame game, int depth, int alpha, int beta, int ply, int tacticalDepth)
    {
        CheckTime(); Nodes++;
        var moves = SearchMoves(game);
        bool check = game.IsInCheck(game.Turn);
        if (moves.Count == 0) return check ? -Mate + ply : 0;
        if (game.DrawReason() != null) return 0;
        if (depth <= 0)
        {
            int score = Evaluate(game);
            if (tacticalDepth <= 0) return score;
            if (!check)
            {
                if (score >= beta) return score;
                alpha = Math.Max(alpha, score);
                moves.RemoveAll(m => !m.IsEnPassant && m.Promotion == PieceType.None && game.GetOccupant(m.To.Col, m.To.Row).Type == PieceType.None);
                if (moves.Count == 0) return score;
            }
        }
        foreach (var move in moves)
        {
            CheckTime();
            var child = game.Clone(); child.ApplyLegalMove(move);
            int score = -Search(child, depth - 1, -beta, -alpha, ply + 1, depth <= 0 ? tacticalDepth - 1 : tacticalDepth);
            if (score >= beta) return score;
            alpha = Math.Max(alpha, score);
        }
        return alpha;
    }

    static List<Move> SearchMoves(ChessGame game)
    {
        var result = new List<Move>();
        foreach (var move in game.GetAllLegalMoves(game.Turn))
        {
            if (!move.MovesInfiltree && game.GetOccupant(move.From.Col, move.From.Row).Type == PieceType.Pawn &&
                move.To.Row == (game.Turn == Color.White ? game.Rows - 1 : 0))
            {
                foreach (var type in new[] { PieceType.Queen, PieceType.Rook, PieceType.Bishop, PieceType.Knight })
                { var promotion = move; promotion.Promotion = type; result.Add(promotion); }
            }
            else result.Add(move);
        }
        result.Sort((a, b) => OrderScore(game, b).CompareTo(OrderScore(game, a)));
        return result;
    }
    static int OrderScore(ChessGame game, Move move) =>
        Value(game.GetOccupant(move.To.Col, move.To.Row).Type) * 10 + (move.IsEnPassant ? 1000 : 0) +
        Value(move.Promotion) + (move.IsCastle ? 80 : 0) + (move.IsPortal ? 20 : 0);

    static int Value(PieceType type) => type switch
    { PieceType.Pawn => 100, PieceType.Knight => 320, PieceType.Bishop => 340, PieceType.Rook => 520, PieceType.Queen => 980, _ => 0 };

    static int Evaluate(ChessGame game)
    {
        int score = 0;
        for (int c = 0; c < game.Cols; c++)
            for (int r = 0; r < game.Rows; r++)
            {
                var piece = game.GetOccupant(c, r);
                if (piece.Type == PieceType.None) continue;
                int center = 9 - (Math.Abs(2 * c - 9) + Math.Abs(2 * r - 9)) / 2;
                int progress = piece.Color == Color.White ? r : 9 - r;
                int value = Value(piece.Type);
                value += piece.Type switch
                {
                    PieceType.Pawn => progress * 8 + center * 2,
                    PieceType.Knight or PieceType.Bishop => center * 7,
                    PieceType.King => -center * 4,
                    _ => center * 2
                };
                score += piece.Color == game.Turn ? value : -value;
            }
        if (game.ArePortalsActive(game.Turn)) score += 45;
        if (game.ArePortalsActive(game.Turn == Color.White ? Color.Black : Color.White)) score -= 45;
        return score;
    }
}
