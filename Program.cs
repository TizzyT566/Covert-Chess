using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace CovertChess
{
    public class Program
    {
        static IntPtr _window = IntPtr.Zero;
        static IntPtr _glContext = IntPtr.Zero;
        static Renderer _renderer = new Renderer();
        static ChessGame _game = new ChessGame();
        static RulesOverlay _rules = new RulesOverlay();
        static GameMenu _menu = new GameMenu();
        static bool _versusAi, _exitRequested;
        static Color _humanSide = Color.White;
        static AiDifficulty _difficulty = AiDifficulty.Medium;
        static Task<Move?> _aiTask;
        static CancellationTokenSource _aiCancellation;
        static string _aiError;
        static bool _pendingCameraRestore;
        static readonly Renderer.CameraView[] _playerViews =
            { Renderer.StartingCamera(Color.White), Renderer.StartingCamera(Color.Black) };

        static Pos? _selected = null;
        static bool _selectedInfiltree;
        static List<Pos> _legalTargets = null;
        static string _pendingShot = null;

        static int _winW = 1280, _winH = 800;
        static int _drawW = 1280, _drawH = 800;

        static int Main(string[] args)
        {
            try { return Run(); }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                return 1;
            }
            finally
            {
                CancelAi();
                _menu.Dispose();
                _rules.Dispose();
                if (_glContext != IntPtr.Zero) Sdl.SDL_GL_DeleteContext(_glContext);
                if (_window != IntPtr.Zero) Sdl.SDL_DestroyWindow(_window);
                Sdl.SDL_Quit();
            }
        }

        static int Run()
        {
            // Test hook: COVERT_CHESS_SHOT=<path> renders a few frames, saves a screenshot, then exits.
            string shotPath = Environment.GetEnvironmentVariable("COVERT_CHESS_SHOT");

            if (!Sdl.Init())
            {
                Console.Error.WriteLine("Failed to initialize SDL: " + Sdl.Error);
                return 1;
            }

            uint flags = Sdl.SDL_WINDOW_OPENGL | Sdl.SDL_WINDOW_RESIZABLE;
            int samples;
            (_window, _glContext, samples) = Sdl.CreateGlWindow(
                "Covert Chess - 3D Chess with Infiltrees", 0x2FFF0000, 0x2FFF0000, _winW, _winH, flags);
            if (samples > 1) Gl.glEnable(Gl.GL_MULTISAMPLE);
            Console.WriteLine(samples > 1 ? $"Antialiasing: {samples}x MSAA" : "Antialiasing unavailable on this graphics driver");

            Gl.glEnable(Gl.GL_DEPTH_TEST);
            Gl.glDepthFunc(Gl.GL_LESS_EQUAL);

            UpdateViewport();
            _menu.LoadSettings();
            UpdateTitle();
            string preview = Environment.GetEnvironmentVariable("COVERT_CHESS_SCREEN");
            if (preview == "options") _menu.Screen = MenuScreen.Options;
            if (preview == "ai") _menu.Screen = MenuScreen.AiSetup;
            if (preview == "game" || Environment.GetEnvironmentVariable("COVERT_CHESS_RULES") == "1")
                StartGame(false);
            if (Environment.GetEnvironmentVariable("COVERT_CHESS_RULES") == "1") _rules.Toggle();

            bool running = true;
            int frameCount = 0;
            const int autoShotFrames = 60; // ~1s of frames at the delay below
            int exitCode = 0;
            using var e = Sdl.SdlEvent.Create();
            var frameClock = System.Diagnostics.Stopwatch.StartNew();
            double lastFrameTime = frameClock.Elapsed.TotalSeconds;

            while (running)
            {
                while (Sdl.SDL_PollEvent(e.buf) != 0)
                {
                    if (e.Type == Sdl.SDL_QUIT)
                        running = false;

                    else if (e.Type == Sdl.SDL_WINDOWEVENT &&
                        (e.WindowEventId == Sdl.SDL_WINDOWEVENT_RESIZED || e.WindowEventId == Sdl.SDL_WINDOWEVENT_SIZE_CHANGED))
                    {
                        UpdateViewport();
                    }

                    else if (e.Type == Sdl.SDL_MOUSEBUTTONDOWN && e.Button == Sdl.MOUSE_LEFT)
                    {
                        HandleClick(e.X, e.Y);
                    }

                    else if (e.Type == Sdl.SDL_MOUSEWHEEL)
                    {
                        int wheel = e.WheelY * (e.WheelFlipped ? -1 : 1);
                        if (_rules.IsOpen) _rules.Scroll(wheel);
                        else if (!_menu.IsOpen && !_renderer.IsAnimating) { _renderer.Zoom(-wheel * 0.15f); RememberCamera(); }
                    }

                    else if (e.Type == Sdl.SDL_MOUSEMOTION)
                    {
                        _rules.SetPointer(e.X, e.Y);
                        _menu.SetPointer(e.X, e.Y);
                        if (!_rules.IsOpen && !_menu.IsOpen && !_renderer.IsAnimating && (e.MotionState & (1u << (Sdl.MOUSE_RIGHT - 1))) != 0)
                        {
                            _renderer.Orbit(-e.XRel * 0.008f, e.YRel * 0.008f);
                            RememberCamera();
                        }
                    }

                    else if (e.Type == Sdl.SDL_KEYDOWN)
                    {
                        int key = e.Keycode;
                        if (!_menu.IsOpen && _rules.HandleKey(key, e.KeyRepeat)) continue;
                        if (key == Sdl.KEY_ESCAPE && !e.KeyRepeat)
                        { _menu.Escape(); if (_menu.IsOpen) CancelAi(); }
                        else if (key == Sdl.KEY_R && !e.KeyRepeat && !_menu.IsOpen) ResetGame();
                        else if (key == Sdl.KEY_S && !e.KeyRepeat) _pendingShot = "screenshot.png";
                    }
                }

                if (!running || _exitRequested) break;
                double now = frameClock.Elapsed.TotalSeconds;
                AdvancePresentation((float)(now - lastFrameTime));
                lastFrameTime = now;
                UpdateAi();

                // Render, then capture the back buffer BEFORE swapping so the
                // screenshot reflects the frame that is about to be shown.
                _renderer.Render(_game);
                _menu.Draw(GameStatus(), _renderer.PreviousMoveLabel);
                if (!_menu.IsOpen) _rules.Draw();

                if (shotPath != null)
                    frameCount++;

                if (_pendingShot != null || (shotPath != null && frameCount >= autoShotFrames))
                {
                    string path = _pendingShot ?? shotPath;
                    try
                    {
                        _renderer.SaveScreenshot(path);
                        Console.WriteLine($"Screenshot saved to {path}");
                    }
                    catch (Exception ex)
                    {
                        Console.Error.WriteLine("Screenshot failed: " + ex.Message);
                        exitCode = 1;
                    }
                    _pendingShot = null;
                }

                Sdl.SDL_GL_SwapWindow(_window);

                if (shotPath != null && frameCount >= autoShotFrames)
                    running = false;

                Sdl.SDL_Delay(8);
            }

            return exitCode;
        }

        static void UpdateViewport()
        {
            Sdl.SDL_GetWindowSize(_window, out _winW, out _winH);
            Sdl.SDL_GL_GetDrawableSize(_window, out _drawW, out _drawH);
            _renderer.SetViewport(_drawW, _drawH);
            _rules.SetViewport(_winW, _winH, _drawW, _drawH);
            _menu.SetViewport(_winW, _winH, _drawW, _drawH);
        }

        static void ResetGame()
        {
            CancelAi();
            _renderer.ClearMoveEffects(); _pendingCameraRestore = false;
            _game.Setup();
            _aiError = null;
            if (!_versusAi) _renderer.SetCamera(_playerViews[(int)_game.Turn]);
            _selected = null;
            _selectedInfiltree = false;
            _legalTargets = null;
            _renderer.SetSelection(null, null);
            UpdateTitle();
        }

        static void UpdateTitle()
        {
            string status = GameStatus();
            string selection = _selectedInfiltree && _selected.HasValue ? " | Infiltree selected" : "";
            if (_window != IntPtr.Zero)
                Sdl.SDL_SetWindowTitle(_window, $"Covert Chess — {status}{selection} | Esc: menu | H: rules | Right-drag: orbit | R: reset | S: screenshot");
        }

        static string GameStatus()
        {
            if (_renderer.ActiveAnimation is MoveAnimation animation)
                return $"{animation.MovingPiece.Color} {(animation.UsesPortal ? "infiltrating" : animation.Move.IsCastle ? "castling" : "moving")}…";
            if (_game.GameOver) return _game.Result == "checkmate"
                ? $"Checkmate — {(_game.Turn == Color.White ? "Black" : "White")} wins"
                : $"Draw — {_game.Result}";
            if (_aiError != null) return _aiError;
            string status = $"{_game.Turn} to move{(_game.IsInCheck(_game.Turn) ? " — check" : "")}";
            return _versusAi ? $"{status}  ·  {_difficulty} AI{(_game.Turn != _humanSide ? " thinking…" : $"  ·  You: {_humanSide}")}" : status;
        }

        static void RememberCamera()
        {
            if (!_versusAi) _playerViews[(int)_game.Turn] = _renderer.GetCamera();
        }
        static void FinishTurn()
        {
            _selected = null; _selectedInfiltree = false; _legalTargets = null;
            _renderer.SetSelection(null, null);
            if (!_versusAi && !_renderer.IsAnimating) _renderer.SetCamera(_playerViews[(int)_game.Turn]);
            UpdateTitle();
        }

        static void AdvancePresentation(float seconds)
        {
            if (_menu.IsOpen || _rules.IsOpen) return;
            if (_renderer.AdvanceAnimation(seconds))
            {
                if (_pendingCameraRestore && !_versusAi) _renderer.SetCamera(_playerViews[(int)_game.Turn]);
                _pendingCameraRestore = false;
                UpdateTitle();
            }
        }

        static bool PlayMove(Move move)
        {
            var before = _game.Clone();
            if (!_game.MakeMove(move)) return false;
            _renderer.BeginMove(before, move);
            _pendingCameraRestore = !_versusAi;
            FinishTurn();
            return true;
        }

        static void StartGame(bool versusAi)
        {
            CancelAi();
            _renderer.ClearMoveEffects(); _pendingCameraRestore = false;
            _versusAi = versusAi; _humanSide = _menu.HumanSide; _difficulty = _menu.Difficulty;
            _game = new ChessGame(_menu.Options); _aiError = null;
            _menu.Screen = MenuScreen.Playing; _menu.HasGame = true;
            if (_rules.IsOpen) _rules.Toggle();
            _playerViews[0] = Renderer.StartingCamera(Color.White);
            _playerViews[1] = Renderer.StartingCamera(Color.Black);
            _renderer.SetCamera(Renderer.StartingCamera(versusAi ? _humanSide : Color.White));
            FinishTurn();
        }

        static void CancelAi()
        {
            if (_aiCancellation != null) { _aiCancellation.Cancel(); _aiCancellation.Dispose(); _aiCancellation = null; }
            if (_aiTask != null)
                _ = _aiTask.ContinueWith(t => { _ = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
            _aiTask = null;
        }

        static void UpdateAi()
        {
            if (_menu.IsOpen || _rules.IsOpen || _renderer.IsAnimating || !_versusAi || _game.GameOver || _game.Turn == _humanSide || _aiError != null) return;
            if (_aiTask == null)
            {
                var snapshot = _game.Clone(); var difficulty = _difficulty;
                _aiCancellation = new CancellationTokenSource(); var token = _aiCancellation.Token;
                _aiTask = Task.Run(() => new ChessAi().ChooseMove(snapshot, difficulty, token), token);
                return;
            }
            if (!_aiTask.IsCompleted) return;
            try
            {
                var move = _aiTask.GetAwaiter().GetResult();
                if (move.HasValue)
                {
                    if (!PlayMove(move.Value)) throw new InvalidOperationException("AI returned an illegal move");
                }
                else _game.UpdateOutcome();
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { Console.Error.WriteLine(ex); _aiError = "AI stopped — press R to restart or Esc for menu"; }
            finally { CancelAi(); UpdateTitle(); }
        }

        static void HandleClick(int mouseX, int mouseY)
        {
            _menu.SetViewport(_winW, _winH, _drawW, _drawH);
            if (_menu.IsOpen)
            {
                var action = _menu.HandleClick(mouseX, mouseY);
                if (action == MenuAction.PlayHuman) StartGame(false);
                else if (action == MenuAction.PlayAi) StartGame(true);
                else if (action == MenuAction.Exit) _exitRequested = true;
                return;
            }
            _rules.SetViewport(_winW, _winH, _drawW, _drawH);
            if (_rules.HandleClick(mouseX, mouseY)) return;
            _menu.HandleClick(mouseX, mouseY);
            if (_menu.IsOpen) { CancelAi(); return; }
            if (_renderer.IsAnimating) return;
            if (_versusAi && _game.Turn != _humanSide) return;
            if (_game.GameOver) return;

            if (_winW <= 0 || _winH <= 0) return;
            Pos? target = _renderer.Pick((int)((long)mouseX * _drawW / _winW), (int)((long)mouseY * _drawH / _winH), _game);
            if (target == null) return;
            Pos t = target.Value;

            // If a piece is already selected and this is a legal move, make the move.
            if (_selected != null && _legalTargets != null)
            {
                foreach (var lt in _legalTargets)
                {
                    if (lt.Col == t.Col && lt.Row == t.Row)
                    {
                        var moves = _game.GetLegalMoves(_selected.Value, _game.Turn, _selectedInfiltree);
                        foreach (var m in moves)
                        {
                            if (m.To.Col == t.Col && m.To.Row == t.Row)
                            {
                                RememberCamera();
                                if (!PlayMove(m)) return;
                                return;
                            }
                        }
                    }
                }
            }

            // Otherwise, try to select a piece of the current color.
            var occupant = _game.GetOccupant(t.Col, t.Row);
            var infiltree = _game.GetInfiltree(t.Col, t.Row);
            bool ownsOccupant = occupant.Type != PieceType.None && occupant.Color == _game.Turn;
            bool ownsInfiltree = occupant.Type == PieceType.None && infiltree.Type != PieceType.None && infiltree.Color == _game.Turn;
            if (ownsOccupant || ownsInfiltree)
            {
                // An occupied Infiltree is pinned: only its top piece is selectable.
                _selectedInfiltree = ownsInfiltree;
                _selected = t;
                _legalTargets = new List<Pos>();
                foreach (var m in _game.GetLegalMoves(t, _game.Turn, _selectedInfiltree))
                    _legalTargets.Add(m.To);
            }
            else
            {
                _selected = null;
                _selectedInfiltree = false;
                _legalTargets = null;
            }

            _renderer.SetSelection(_selected, _legalTargets);
            UpdateTitle();
        }
    }
}
