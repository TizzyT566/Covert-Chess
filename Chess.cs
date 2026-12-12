using System;
using System.Collections.Generic;

namespace CovertChess
{
    public enum PieceType { None, Pawn, Rook, Knight, Bishop, Queen, King, Infiltree }
    public enum Color { White, Black }

    public struct Pos
    {
        public int Col; // 0..9
        public int Row; // 0..9
        public Pos(int c, int r) { Col = c; Row = r; }
        public bool Equals(Pos o) => Col == o.Col && Row == o.Row;
        public override string ToString() => $"({Col},{Row})";
    }

    public struct Piece
    {
        public PieceType Type;
        public Color Color;
        public static readonly Piece Empty = new Piece { Type = PieceType.None, Color = Color.White };
    }

    public struct Move
    {
        public Pos From;
        public Pos To;
        public bool MovesInfiltree; // Identifies portal movement; an occupied portal cannot move.
        public bool IsPortal;
        public Pos? PortalEntry;
        public Pos? PortalExit;
        public bool IsCastle;
        public bool IsEnPassant;
        public PieceType Promotion; // None defaults to Queen when a pawn reaches the last rank.
    }

    /// <summary>
    /// Chess on a 10x10 board with a special "Infiltree" piece.
    /// Infiltrees start in the four corners (two per side, on the back rank).
    /// They move like a queen or knight without capturing, and persist underneath occupants.
    /// </summary>
    public partial class ChessGame
    {
        public const int BoardColumns = 10;
        public const int BoardRows = 10;
        const int COLS = BoardColumns;
        const int ROWS = BoardRows;

        Piece[,] board;
        // Portals are a separate layer so occupying one never captures or erases it.
        Piece[,] infiltrees;
        Color turn;
        bool gameOver;
        string result;

        public int Cols => COLS;
        public int Rows => ROWS;
        public Color Turn => turn;
        public bool GameOver => gameOver;
        public string Result => result;

        public ChessGame(GameOptions options = null) { Options = options ?? new GameOptions(); Setup(); }

        public Piece GetPiece(int c, int r) => board[c, r].Type != PieceType.None ? board[c, r] : infiltrees[c, r];
        public Piece GetOccupant(int c, int r) => board[c, r];
        public Piece GetInfiltree(int c, int r) => infiltrees[c, r];

        public void Setup()
        {
            board = new Piece[COLS, ROWS];
            infiltrees = new Piece[COLS, ROWS];
            for (int c = 0; c < COLS; c++)
                for (int r = 0; r < ROWS; r++)
                    board[c, r] = Piece.Empty;

            // Infiltrees in the four corners.
            SetPiece(0, 0, new Piece { Type = PieceType.Infiltree, Color = Color.White });
            SetPiece(9, 0, new Piece { Type = PieceType.Infiltree, Color = Color.White });
            SetPiece(0, ROWS - 1, new Piece { Type = PieceType.Infiltree, Color = Color.Black });
            SetPiece(COLS - 1, ROWS - 1, new Piece { Type = PieceType.Infiltree, Color = Color.Black });

            // Back ranks: R N B Q K B N R in columns 1..8.
            var back = new[] { PieceType.Rook, PieceType.Knight, PieceType.Bishop, PieceType.Queen, PieceType.King, PieceType.Bishop, PieceType.Knight, PieceType.Rook };
            for (int i = 0; i < 8; i++)
            {
                SetPiece(1 + i, 0, new Piece { Type = back[i], Color = Color.White });
                SetPiece(1 + i, ROWS - 1, new Piece { Type = back[i], Color = Color.Black });
            }

            // Pawns: full rows (including directly in front of the Infiltrees).
            for (int c = 0; c < COLS; c++)
            {
                SetPiece(c, 1, new Piece { Type = PieceType.Pawn, Color = Color.White });
                SetPiece(c, ROWS - 2, new Piece { Type = PieceType.Pawn, Color = Color.Black });
            }

            turn = Color.White;
            gameOver = false;
            result = null;
            ResetHistory();
        }

        // Position editing: None clears both layers; an ordinary piece preserves a portal underneath.
        public void SetPiece(int c, int r, Piece p)
        {
            InvalidateHistory();
            if (p.Type == PieceType.Infiltree) infiltrees[c, r] = p;
            else
            {
                board[c, r] = p;
                if (p.Type == PieceType.None) infiltrees[c, r] = Piece.Empty;
            }
        }

        public void SetOccupant(int c, int r, Piece p)
        {
            if (p.Type == PieceType.Infiltree) throw new ArgumentException("Use SetPiece to place an Infiltree.", nameof(p));
            InvalidateHistory();
            board[c, r] = p;
        }

        static bool InBounds(int c, int r) => c >= 0 && c < COLS && r >= 0 && r < ROWS;

        public bool ArePortalsActive(Color color)
        {
            int count = 0;
            for (int c = 0; c < COLS; c++)
                for (int r = 0; r < ROWS; r++)
                    if (infiltrees[c, r].Type == PieceType.Infiltree && infiltrees[c, r].Color == color)
                    {
                        count++;
                        if (board[c, r].Type != PieceType.None && board[c, r].Color != color) return false;
                    }
            return count == 2;
        }

        bool TryPortalExit(Pos entry, Pos from, Color color, out Pos exit)
        {
            exit = default;
            var portal = infiltrees[entry.Col, entry.Row];
            if (portal.Type != PieceType.Infiltree || portal.Color != color || !ArePortalsActive(color)) return false;
            if (board[entry.Col, entry.Row].Type != PieceType.None && !entry.Equals(from)) return false;
            for (int c = 0; c < COLS; c++)
                for (int r = 0; r < ROWS; r++)
                    if (infiltrees[c, r].Type == PieceType.Infiltree && infiltrees[c, r].Color == color &&
                        (c != entry.Col || r != entry.Row))
                    {
                        exit = new Pos(c, r);
                        return board[c, r].Type == PieceType.None;
                    }
            return false;
        }

        // ---- Move generation (pseudo-legal: ignores own-king safety) ----

        public List<Move> GetPseudoLegalMoves(Pos from, Color color, bool moveInfiltree = false)
        {
            var moves = new List<Move>();
            if (!InBounds(from.Col, from.Row)) return moves;
            var piece = moveInfiltree ? infiltrees[from.Col, from.Row] : GetPiece(from.Col, from.Row);
            if (piece.Type == PieceType.None || piece.Color != color) return moves;

            switch (piece.Type)
            {
                case PieceType.Pawn: PawnMoves(from, color, moves); break;
                case PieceType.Rook: SlideMoves(from, color, new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }, moves); break;
                case PieceType.Bishop: SlideMoves(from, color, new[] { (1, 1), (1, -1), (-1, 1), (-1, -1) }, moves); break;
                case PieceType.Queen:
                    SlideMoves(from, color, new[] { (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (1, -1), (-1, 1), (-1, -1) }, moves);
                    break;
                case PieceType.Infiltree: InfiltreeMoves(from, moves); break;
                case PieceType.Knight: KnightMoves(from, color, moves); break;
                case PieceType.King: StepMoves(from, color, new[] { (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (1, -1), (-1, 1), (-1, -1) }, moves); break;
            }
            if (piece.Type == PieceType.Infiltree)
                for (int i = 0; i < moves.Count; i++)
                {
                    var move = moves[i];
                    move.MovesInfiltree = true;
                    moves[i] = move;
                }
            return moves;
        }

        void InfiltreeMoves(Pos from, List<Move> moves)
        {
            // Either side's occupant pins the Infiltree until the top piece leaves.
            // A disabled portal pair does not restrict an unoccupied ring's movement.
            if (board[from.Col, from.Row].Type != PieceType.None) return;
            foreach (var (dc, dr) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (1, -1), (-1, 1), (-1, -1) })
                for (int c = from.Col + dc, r = from.Row + dr; InBounds(c, r); c += dc, r += dr)
                {
                    if (GetPiece(c, r).Type != PieceType.None) break;
                    moves.Add(new Move { From = from, To = new Pos(c, r) });
                }
            foreach (var (dc, dr) in new[] { (1, 2), (2, 1), (2, -1), (1, -2), (-1, -2), (-2, -1), (-2, 1), (-1, 2) })
            {
                int c = from.Col + dc, r = from.Row + dr;
                if (InBounds(c, r) && GetPiece(c, r).Type == PieceType.None)
                    moves.Add(new Move { From = from, To = new Pos(c, r) });
            }
        }

        void PawnMoves(Pos from, Color color, List<Move> moves)
        {
            int forward = (color == Color.White) ? 1 : -1;
            int startRow = (color == Color.White) ? 1 : ROWS - 2;

            // straight advance
            int c = from.Col;
            int r = from.Row + forward;
            if (InBounds(c, r) && board[c, r].Type == PieceType.None)
            {
                AddMove(from, new Pos(c, r), color, moves);
                PawnPortal(from, new Pos(c, r), 0, forward, color, false, moves);
                if (from.Row == startRow && board[c, r].Type == PieceType.None)
                {
                    int r2 = from.Row + 2 * forward;
                    if (InBounds(c, r2) && board[c, r2].Type == PieceType.None)
                    {
                        AddMove(from, new Pos(c, r2), color, moves);
                        PawnPortal(from, new Pos(c, r2), 0, forward, color, false, moves);
                    }
                }
            }

            // diagonal captures
            foreach (int dc in new[] { -1, 1 })
            {
                PawnPortal(from, from, dc, forward, color, true, moves);
                int cc = from.Col + dc;
                int rr = from.Row + forward;
                if (!InBounds(cc, rr)) continue;
                var p = board[cc, rr];
                if (p.Type != PieceType.None && p.Color != color)
                    AddMove(from, new Pos(cc, rr), color, moves);
                if (Options.EnPassant && color == turn && enPassantTarget is Pos ep && ep.Equals(new Pos(cc, rr)) &&
                    p.Type == PieceType.None && board[cc, from.Row].Type == PieceType.Pawn && board[cc, from.Row].Color != color)
                    moves.Add(new Move { From = from, To = ep, IsEnPassant = true });
                PawnPortal(from, new Pos(cc, rr), dc, forward, color, true, moves);
            }
            PawnPortal(from, from, 0, forward, color, false, moves);
        }

        void PawnPortal(Pos from, Pos entry, int dc, int dr, Color color, bool capture, List<Move> moves)
        {
            if (!TryPortalExit(entry, from, color, out var exit)) return;
            var to = new Pos(exit.Col + dc, exit.Row + dr);
            if (!InBounds(to.Col, to.Row)) return;
            var occupant = board[to.Col, to.Row];
            if (capture ? occupant.Type != PieceType.None && occupant.Color != color : occupant.Type == PieceType.None)
                AddMove(from, to, color, moves, true, entry, exit);
        }

        void SlideMoves(Pos from, Color color, (int dc, int dr)[] dirs, List<Move> moves)
        {
            // Starting on an Infiltree has no incoming direction: offer every normal
            // ray from the paired exit. Passing through one mid-move keeps its ray.
            foreach (var (dc, dr) in dirs)
            {
                TraceSlide(from, new Pos(from.Col + dc, from.Row + dr), color, dc, dr, moves, false);
                if (TryPortalExit(from, from, color, out var exit))
                    TraceSlide(from, new Pos(exit.Col + dc, exit.Row + dr), color, dc, dr, moves, true, from, exit);
            }
        }

        void TraceSlide(Pos from, Pos start, Color color, int dc, int dr, List<Move> moves, bool usedPortal, Pos? entry = null, Pos? portalExit = null)
        {
            for (int c = start.Col, r = start.Row; InBounds(c, r); c += dc, r += dr)
            {
                var to = new Pos(c, r);
                var occupant = board[c, r];
                AddMove(from, to, color, moves, usedPortal, entry, portalExit);
                if (occupant.Type != PieceType.None) break;
                // Preserve the ordinary ray and also branch from the paired portal.
                // One traversal per move prevents portal cycles and self-return moves.
                if (!usedPortal && TryPortalExit(to, from, color, out var exit))
                    TraceSlide(from, new Pos(exit.Col + dc, exit.Row + dr), color, dc, dr, moves, true, to, exit);
            }
        }

        void StepMoves(Pos from, Color color, (int dc, int dr)[] dirs, List<Move> moves)
        {
            // A king/knight already on its own portal may choose any normal offset
            // from the paired exit, independent of how it arrived on the prior turn.
            foreach (var (dc, dr) in dirs)
            {
                int c = from.Col + dc;
                int r = from.Row + dr;
                if (InBounds(c, r))
                {
                    var entry = new Pos(c, r);
                    AddMove(from, entry, color, moves);
                    if (TryPortalExit(entry, from, color, out var exit))
                        AddMove(from, new Pos(exit.Col + dc, exit.Row + dr), color, moves, true, entry, exit);
                }
                if (TryPortalExit(from, from, color, out var sourceExit))
                    AddMove(from, new Pos(sourceExit.Col + dc, sourceExit.Row + dr), color, moves, true, from, sourceExit);
            }
        }

        void KnightMoves(Pos from, Color color, List<Move> moves)
        {
            var dirs = new[] { (1, 2), (2, 1), (2, -1), (1, -2), (-1, -2), (-2, -1), (-2, 1), (-1, 2) };
            StepMoves(from, color, dirs, moves);
        }

        void AddMove(Pos from, Pos to, Color color, List<Move> moves, bool portal = false, Pos? entry = null, Pos? exit = null)
        {
            if (!InBounds(to.Col, to.Row) || to.Equals(from)) return;
            var p = board[to.Col, to.Row];
            if ((p.Type == PieceType.None || p.Color != color) && !moves.Exists(move => move.To.Equals(to)))
                moves.Add(new Move { From = from, To = to, IsPortal = portal, PortalEntry = entry, PortalExit = exit });
        }

        // ---- Legal moves (respect own-king safety) ----

        public List<Move> GetLegalMoves(Pos from, Color color, bool moveInfiltree = false)
        {
            var legal = new List<Move>();
            foreach (var m in GetPseudoLegalMoves(from, color, moveInfiltree))
                if (board[m.To.Col, m.To.Row].Type != PieceType.King && !MakesCheckOnSelf(m)) legal.Add(m);
            if (!moveInfiltree && InBounds(from.Col, from.Row) && board[from.Col, from.Row].Type == PieceType.King &&
                board[from.Col, from.Row].Color == color) AddCastlingMoves(from, color, legal);
            return legal;
        }

        bool MakesCheckOnSelf(Move m)
        {
            var piece = m.MovesInfiltree ? infiltrees[m.From.Col, m.From.Row] : GetPiece(m.From.Col, m.From.Row);
            var layer = piece.Type == PieceType.Infiltree ? infiltrees : board;
            var captured = layer[m.To.Col, m.To.Row];
            var epCaptured = m.IsEnPassant ? board[m.To.Col, m.From.Row] : Piece.Empty;
            int rookFrom = m.To.Col > m.From.Col ? 8 : 1, rookTo = m.To.Col > m.From.Col ? 6 : 4;
            var rook = m.IsCastle ? board[rookFrom, m.From.Row] : Piece.Empty;
            layer[m.From.Col, m.From.Row] = Piece.Empty;
            layer[m.To.Col, m.To.Row] = piece;
            if (piece.Type == PieceType.Pawn && m.To.Row == (piece.Color == Color.White ? ROWS - 1 : 0))
                layer[m.To.Col, m.To.Row] = new Piece { Type = m.Promotion == PieceType.None ? PieceType.Queen : m.Promotion, Color = piece.Color };
            if (m.IsEnPassant) board[m.To.Col, m.From.Row] = Piece.Empty;
            if (m.IsCastle) { board[rookFrom, m.From.Row] = Piece.Empty; board[rookTo, m.From.Row] = rook; }
            try { return IsInCheck(piece.Color); }
            finally
            {
                layer[m.From.Col, m.From.Row] = piece;
                layer[m.To.Col, m.To.Row] = captured;
                if (m.IsEnPassant) board[m.To.Col, m.From.Row] = epCaptured;
                if (m.IsCastle) { board[rookFrom, m.From.Row] = rook; board[rookTo, m.From.Row] = Piece.Empty; }
            }
        }

        // ---- Check / checkmate / stalemate ----

        public Pos FindKing(Color color)
        {
            for (int c = 0; c < COLS; c++)
                for (int r = 0; r < ROWS; r++)
                    if (board[c, r].Type == PieceType.King && board[c, r].Color == color)
                        return new Pos(c, r);
            return new Pos(-1, -1);
        }

        public bool IsInCheck(Color color)
        {
            Pos king = FindKing(color);
            if (king.Col < 0) return false;
            Color enemy = (color == Color.White) ? Color.Black : Color.White;
            for (int c = 0; c < COLS; c++)
                for (int r = 0; r < ROWS; r++)
                {
                    var p = board[c, r];
                    if (p.Type == PieceType.None || p.Color != enemy) continue;
                    foreach (var m in GetPseudoLegalMoves(new Pos(c, r), enemy))
                        if (m.To.Col == king.Col && m.To.Row == king.Row) return true;
                }
            return false;
        }

        bool HasAnyLegalMove(Color color)
        {
            for (int c = 0; c < COLS; c++)
                for (int r = 0; r < ROWS; r++)
                {
                    var p = GetPiece(c, r);
                    if (p.Type != PieceType.None && p.Color == color && GetLegalMoves(new Pos(c, r), color).Count > 0) return true;
                }
            return false;
        }

        public bool MakeMove(Move m)
        {
            if (gameOver || !InBounds(m.From.Col, m.From.Row) || !InBounds(m.To.Col, m.To.Row)) return false;
            var piece = m.MovesInfiltree ? infiltrees[m.From.Col, m.From.Row] : GetPiece(m.From.Col, m.From.Row);
            if (piece.Type == PieceType.None || piece.Color != turn) return false;
            bool promotes = piece.Type == PieceType.Pawn && m.To.Row == (turn == Color.White ? ROWS - 1 : 0);
            if (m.Promotion != PieceType.None && (!promotes ||
                (m.Promotion != PieceType.Queen && m.Promotion != PieceType.Rook &&
                 m.Promotion != PieceType.Bishop && m.Promotion != PieceType.Knight))) return false;

            // verify legality
            bool ok = false;
            foreach (var lm in GetLegalMoves(m.From, turn, m.MovesInfiltree))
                if (lm.To.Equals(m.To) && (!m.IsCastle || lm.IsCastle) && (!m.IsEnPassant || lm.IsEnPassant) && (!m.IsPortal || lm.IsPortal))
                { var promotion = m.Promotion; m = lm; m.Promotion = promotion; ok = true; break; }
            if (!ok) return false;
            ApplyLegalMove(m);
            UpdateOutcome();
            return true;
        }

        public List<Move> GetAllLegalMoves(Color color)
        {
            var all = new List<Move>();
            for (int c = 0; c < COLS; c++)
                for (int r = 0; r < ROWS; r++)
                {
                    var p = GetPiece(c, r);
                    if (p.Type != PieceType.None && p.Color == color) all.AddRange(GetLegalMoves(new Pos(c, r), color));
                }
            return all;
        }
    }
}
