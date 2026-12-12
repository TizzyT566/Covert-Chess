using System.Text;

namespace CovertChess;

public sealed record GameOptions
{
    public bool Castling { get; init; } = true;
    public bool EnPassant { get; init; } = true;
    public bool Repetition { get; init; } = true;
    public bool FiftyMove { get; init; } = true;
    public bool InsufficientMaterial { get; init; } = true;
}

public partial class ChessGame
{
    public GameOptions Options { get; private set; }
    // White short/long, Black short/long. Rights are never restored by returning home.
    int castlingRights;
    Pos? enPassantTarget;
    int halfmoveClock;
    Dictionary<string, int> repetitions;
    public int HalfmoveClock => halfmoveClock;
    public Pos? EnPassantTarget => enPassantTarget;

    void InvalidateHistory() { repetitions = null; enPassantTarget = null; halfmoveClock = 0; }
    void ResetHistory()
    {
        castlingRights = 15;
        InvalidateHistory();
        EnsureHistory();
    }
    void EnsureHistory()
    {
        if (repetitions == null) repetitions = new Dictionary<string, int> { [PositionKey()] = 1 };
    }

    public ChessGame Clone()
    {
        var copy = (ChessGame)MemberwiseClone();
        copy.board = (Piece[,])board.Clone();
        copy.infiltrees = (Piece[,])infiltrees.Clone();
        copy.repetitions = repetitions == null ? null : new Dictionary<string, int>(repetitions);
        return copy;
    }

    void AddCastlingMoves(Pos from, Color color, List<Move> moves)
    {
        int row = color == Color.White ? 0 : ROWS - 1;
        if (!Options.Castling || from.Col != 5 || from.Row != row || IsInCheck(color)) return;
        for (int side = 0; side < 2; side++)
        {
            int bit = 1 << ((int)color * 2 + side), rookCol = side == 0 ? 8 : 1, step = side == 0 ? 1 : -1;
            var rook = board[rookCol, row];
            if ((castlingRights & bit) == 0 || rook.Type != PieceType.Rook || rook.Color != color) continue;
            bool clear = true;
            for (int c = from.Col + step; c != rookCol; c += step)
                if (board[c, row].Type != PieceType.None) clear = false;
            if (!clear || MakesCheckOnSelf(new Move { From = from, To = new Pos(5 + step, row) })) continue;
            var move = new Move { From = from, To = new Pos(5 + step * 2, row), IsCastle = true };
            if (!MakesCheckOnSelf(move)) moves.Insert(0, move);
        }
    }

    void RemoveRookRight(Pos square, Color color)
    {
        if (square.Row != (color == Color.White ? 0 : ROWS - 1)) return;
        if (square.Col == 8) castlingRights &= ~(1 << ((int)color * 2));
        if (square.Col == 1) castlingRights &= ~(1 << ((int)color * 2 + 1));
    }

    // Used by search only with a freshly generated legal move. Public callers use MakeMove.
    internal void ApplyLegalMove(Move m)
    {
        EnsureHistory();
        var piece = m.MovesInfiltree ? infiltrees[m.From.Col, m.From.Row] : board[m.From.Col, m.From.Row];
        var captured = board[m.To.Col, m.To.Row];
        if (piece.Type == PieceType.King) castlingRights &= ~(3 << ((int)piece.Color * 2));
        if (piece.Type == PieceType.Rook) RemoveRookRight(m.From, piece.Color);
        if (captured.Type == PieceType.Rook) RemoveRookRight(m.To, captured.Color);
        halfmoveClock = piece.Type == PieceType.Pawn || captured.Type != PieceType.None || m.IsEnPassant ? 0 : halfmoveClock + 1;
        enPassantTarget = Options.EnPassant && piece.Type == PieceType.Pawn && !m.IsPortal &&
            m.From.Col == m.To.Col && Math.Abs(m.To.Row - m.From.Row) == 2
            ? new Pos(m.From.Col, (m.From.Row + m.To.Row) / 2) : null;
        var layer = m.MovesInfiltree ? infiltrees : board;
        layer[m.From.Col, m.From.Row] = Piece.Empty;
        if (piece.Type == PieceType.Pawn && m.To.Row == (piece.Color == Color.White ? ROWS - 1 : 0))
            piece.Type = m.Promotion == PieceType.None ? PieceType.Queen : m.Promotion;
        layer[m.To.Col, m.To.Row] = piece;
        if (m.IsEnPassant) board[m.To.Col, m.From.Row] = Piece.Empty;
        if (m.IsCastle)
        {
            int rookFrom = m.To.Col > m.From.Col ? 8 : 1, rookTo = m.To.Col > m.From.Col ? 6 : 4;
            board[rookTo, m.From.Row] = board[rookFrom, m.From.Row];
            board[rookFrom, m.From.Row] = Piece.Empty;
        }
        turn = turn == Color.White ? Color.Black : Color.White;
        string key = PositionKey();
        repetitions[key] = repetitions.GetValueOrDefault(key) + 1;
    }

    public string PositionKey()
    {
        var key = new StringBuilder(220);
        key.Append((int)turn).Append(':').Append(Options.Castling ? castlingRights : 0).Append(':');
        for (int r = 0; r < ROWS; r++)
            for (int c = 0; c < COLS; c++)
            {
                var p = board[c, r]; var ring = infiltrees[c, r];
                key.Append((char)('A' + (int)p.Type + (p.Type == PieceType.None ? 0 : (int)p.Color * 8)));
                key.Append(ring.Type == PieceType.None ? '.' : ring.Color == Color.White ? 'w' : 'b');
            }
        // An unusable (including pinned) EP opportunity does not distinguish positions.
        if (Options.EnPassant && enPassantTarget is Pos ep)
        {
            int row = ep.Row + (turn == Color.White ? -1 : 1);
            foreach (int col in new[] { ep.Col - 1, ep.Col + 1 })
                if (InBounds(col, row) && board[col, row].Type == PieceType.Pawn && board[col, row].Color == turn)
                {
                    var move = new Move { From = new Pos(col, row), To = ep, IsEnPassant = true };
                    if (!MakesCheckOnSelf(move)) { key.Append(':').Append(ep.Col).Append(',').Append(ep.Row); break; }
                }
        }
        return key.ToString();
    }

    public bool HasInsufficientMaterial()
    {
        // With a portal pair even a bare king can give a non-reciprocal check
        // and mate. Do not apply orthodox material shortcuts in that position.
        int whiteRings = 0, blackRings = 0, kings = 0, minors = 0, knights = 0, bishopParity = -1;
        bool mixedBishops = false;
        for (int c = 0; c < COLS; c++)
            for (int r = 0; r < ROWS; r++)
            {
                if (infiltrees[c, r].Type != PieceType.None)
                { if (infiltrees[c, r].Color == Color.White) whiteRings++; else blackRings++; }
                switch (board[c, r].Type)
                {
                    case PieceType.None: break;
                    case PieceType.King: kings++; break;
                    case PieceType.Knight: minors++; knights++; break;
                    case PieceType.Bishop:
                        minors++; int parity = (c + r) % 2;
                        if (bishopParity >= 0 && bishopParity != parity) mixedBishops = true;
                        bishopParity = parity; break;
                    default: return false;
                }
            }
        if (whiteRings >= 2 || blackRings >= 2 || kings != 2) return false;
        return minors <= 1 || (knights == 0 && !mixedBishops);
    }

    internal string DrawReason()
    {
        if (Options.InsufficientMaterial && HasInsufficientMaterial()) return "insufficient material";
        if (Options.FiftyMove && halfmoveClock >= 100) return "50-move rule";
        if (Options.Repetition && repetitions != null && repetitions.GetValueOrDefault(PositionKey()) >= 3) return "threefold repetition";
        return null;
    }

    public void UpdateOutcome()
    {
        EnsureHistory();
        if (!HasAnyLegalMove(turn)) { gameOver = true; result = IsInCheck(turn) ? "checkmate" : "stalemate"; }
        else if (DrawReason() is string draw) { gameOver = true; result = draw; }
    }
}
