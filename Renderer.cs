using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace CovertChess
{
    /// <summary>3D OpenGL renderer for the chess board, pieces and camera.</summary>
    public partial class Renderer
    {
        const int COLS = ChessGame.BoardColumns;
        const int ROWS = ChessGame.BoardRows;

        float camAzimuth = -0.6f;   // orbit angle around Y
        float camElevation = 0.95f;  // elevation above horizon
        float camDistance = 24.5f;   // fits the 10x10 board and its frame at the initial viewport

        float targetX = 0f, targetY = 0.4f, targetZ = 0f;

        int winW = 1280, winH = 800;

        Pos? _selected;
        List<Pos> _legalTargets;

        float[] _m; // combined projection*view matrix (column-major)
        float materialR, materialG, materialB;

        static (float red, float green, float blue) SideColor(Color side) =>
            side == Color.White ? (1.0f, 0.98f, 0.93f) : (0.09f, 0.12f, 0.18f);

        // Midtone blue and copper squares separate both the ivory and ink-colored pieces
        // from the board, using hue as well as brightness to distinguish the four groups.
        static (float red, float green, float blue) SquareColor(bool light) =>
            light ? (0.48f, 0.64f, 0.78f) : (0.56f, 0.37f, 0.23f);

        void Material(float r, float g, float b)
        {
            materialR = r; materialG = g; materialB = b;
        }

        void Shade(float nx, float ny, float nz)
        {
            float length = MathF.Sqrt(nx * nx + ny * ny + nz * nz);
            if (length > 0) { nx /= length; ny /= length; nz /= length; }
            float diffuse = MathF.Max(0, -0.45f * nx + 0.8f * ny + 0.4f * nz);
            float brightness = 0.48f + 0.52f * diffuse;
            float sheen = 0.1f * MathF.Pow(MathF.Max(0, -0.25f * nx + 0.94f * ny + 0.23f * nz), 20);
            Gl.glColor4f(MathF.Min(1, materialR * brightness + sheen),
                MathF.Min(1, materialG * brightness + sheen), MathF.Min(1, materialB * brightness + sheen), modelOpacity);
        }

        public Renderer() { }

        public readonly record struct CameraView(float Azimuth, float Elevation, float Distance);
        public CameraView GetCamera() => new(camAzimuth, camElevation, camDistance);
        public void SetCamera(CameraView view)
        {
            camAzimuth = view.Azimuth;
            camElevation = Math.Clamp(view.Elevation, .15f, 1.4f);
            camDistance = Math.Clamp(view.Distance, 7, 30);
        }
        public static CameraView StartingCamera(Color side) => new(side == Color.White ? MathF.PI : 0, .95f, 24.5f);

        public void SetViewport(int w, int h) { winW = Math.Max(1, w); winH = Math.Max(1, h); }

        // ---- Camera controls ----
        public void Orbit(float dAz, float dEl)
        {
            camAzimuth += dAz;
            camElevation += dEl;
            if (camElevation > 1.4f) camElevation = 1.4f;
            if (camElevation < 0.15f) camElevation = 0.15f;
        }

        public void Zoom(float amount)
        {
            camDistance += amount;
            if (camDistance > 30f) camDistance = 30f;
            if (camDistance < 7f) camDistance = 7f;
        }

        public float[] CameraPosition()
        {
            float ce = (float)Math.Cos(camElevation), se = (float)Math.Sin(camElevation);
            float ca = (float)Math.Cos(camAzimuth), sa = (float)Math.Sin(camAzimuth);
            return new float[]
            {
                targetX + camDistance * ce * sa,
                targetY + camDistance * se,
                targetZ + camDistance * ce * ca
            };
        }

        // Builds the combined projection*view matrix used by V(). Called every frame from
        // Render(); also callable on demand (e.g. Project).
        public void ComputeMatrix()
        {
            float[] eye = CameraPosition();
            float[] proj = Mat4.Perspective((float)Math.PI / 5.0f, (float)winW / winH, 0.1f, 200f);
            float[] view = Mat4.LookAt(eye[0], eye[1], eye[2], targetX, targetY, targetZ, 0, 1, 0);

            // Multiply(a,b) computes the row-major product of its inputs; with column-major
            // storage that equals B*A when read back as column-major. We need clip = Proj*View*world,
            // so pass (view, proj). The GL modelview/projection matrices stay identity and V()
            // passes our pre-computed clip coordinates through unchanged.
            _m = Multiply(view, proj);
        }

        /// <summary>Projects a world-space point to NDC with the current camera; null if behind the camera.</summary>
        public float[] Project(float x, float y, float z)
        {
            ComputeMatrix();
            float cx = _m[0] * x + _m[4] * y + _m[8] * z + _m[12];
            float cy = _m[1] * x + _m[5] * y + _m[9] * z + _m[13];
            float cz = _m[2] * x + _m[6] * y + _m[10] * z + _m[14];
            float cw = _m[3] * x + _m[7] * y + _m[11] * z + _m[15];
            if (Math.Abs(cw) < 1e-9f || cw <= 0f) return null; // behind the camera / at infinity
            return new float[] { cx / cw, cy / cw, cz / cw };
        }

        // ---- Rendering entry point ----
        public void Render(ChessGame game)
        {
            Gl.glViewport(0, 0, winW, winH);
            Gl.glClearColor(0.06f, 0.07f, 0.12f, 1f);
            Gl.glClear(Gl.GL_COLOR_BUFFER_BIT | Gl.GL_DEPTH_BUFFER_BIT);

            ComputeMatrix();

            Gl.glMatrixMode(Gl.GL_PROJECTION);
            Gl.glLoadIdentity();
            Gl.glMatrixMode(Gl.GL_MODELVIEW);
            Gl.glLoadIdentity();

            DrawBackdrop();
            DrawShadow(0, 0, -0.3f, 7.4f, 7.4f, 0.42f);
            DrawBoard(game);
            DrawPreviousMove();
            DrawPieces(game);
        }

        void DrawBackdrop()
        {
            Gl.glDisable(Gl.GL_DEPTH_TEST);
            Gl.glBegin(Gl.GL_QUADS);
            Gl.glColor3f(0.12f, 0.17f, 0.19f);
            Gl.glVertex3f(-1, -1, 0); Gl.glVertex3f(1, -1, 0);
            Gl.glColor3f(0.035f, 0.05f, 0.075f);
            Gl.glVertex3f(1, 1, 0); Gl.glVertex3f(-1, 1, 0);
            Gl.glEnd();
            Gl.glEnable(Gl.GL_DEPTH_TEST);
        }

        void DrawShadow(float x, float z, float height, float radiusX, float radiusZ, float opacity)
        {
            Gl.glEnable(Gl.GL_BLEND);
            Gl.glBlendFunc(Gl.GL_SRC_ALPHA, Gl.GL_ONE_MINUS_SRC_ALPHA);
            Gl.glDepthMask(0);
            Gl.glBegin(Gl.GL_TRIANGLES);
            for (int i = 0; i < 40; i++)
            {
                float a0 = i * MathF.Tau / 40, a1 = (i + 1) * MathF.Tau / 40;
                Gl.glColor4f(0.015f, 0.02f, 0.025f, opacity);
                V(x, height, z);
                Gl.glColor4f(0.015f, 0.02f, 0.025f, 0);
                V(x + radiusX * MathF.Cos(a0), height, z + radiusZ * MathF.Sin(a0));
                V(x + radiusX * MathF.Cos(a1), height, z + radiusZ * MathF.Sin(a1));
            }
            Gl.glEnd();
            Gl.glDepthMask(1);
            Gl.glDisable(Gl.GL_BLEND);
        }

        // ---- Board squares ----
        void DrawBoard(ChessGame game)
        {
            Material(0.22f, 0.14f, 0.10f);
            DrawBox(0, 0, COLS + 0.55f, 0.22f, ROWS + 0.55f, -0.27f);
            Material(0.68f, 0.51f, 0.29f);
            DrawBox(0, 0, COLS + 0.4f, 0.035f, ROWS + 0.4f, -0.065f);
            Material(0.19f, 0.12f, 0.08f);
            DrawBox(0, 0, COLS + 0.32f, 0.035f, ROWS + 0.32f, -0.05f);
            for (int c = 0; c < COLS; c++)
                for (int r = 0; r < ROWS; r++)
                {
                    float x = c - (COLS - 1) / 2f;
                    float z = r - (ROWS - 1) / 2f;

                    bool light = ((c + r) % 2 == 0);
                    var color = SquareColor(light);
                    Material(color.red, color.green, color.blue);
                    DrawBox(x, z, 0.992f, 0.04f, 0.992f, -0.04f);
                }

        }

        void DrawInfiltreeRing(float c, float r, Color side, bool active)
        {
            float x = c - (COLS - 1) / 2f;
            float z = r - (ROWS - 1) / 2f;
            var (red, green, blue) = SideColor(side);
            float intensity = active ? 1f : 0.78f;
            red *= intensity; green *= intensity; blue *= intensity;

            // A low, round tube lies flat on the square and surrounds an occupant's base.
            const int segments = 64, tubeSegments = 10;
            const float radius = 0.4f, tubeRadius = 0.045f, centerHeight = 0.05f;
            Gl.glBegin(Gl.GL_QUADS);
            for (int i = 0; i < segments; i++)
            {
                float a0 = i * MathF.Tau / segments, a1 = (i + 1) * MathF.Tau / segments;
                for (int j = 0; j < tubeSegments; j++)
                {
                    float b0 = j * MathF.Tau / tubeSegments, b1 = (j + 1) * MathF.Tau / tubeSegments;
                    float shade = 0.65f + 0.35f * MathF.Max(0, MathF.Sin((b0 + b1) / 2));
                    Gl.glColor4f(red * shade, green * shade, blue * shade, modelOpacity);
                    float r0 = radius + tubeRadius * MathF.Cos(b0), r1 = radius + tubeRadius * MathF.Cos(b1);
                    float y0 = centerHeight + tubeRadius * MathF.Sin(b0), y1 = centerHeight + tubeRadius * MathF.Sin(b1);
                    V(x + r0 * MathF.Cos(a0), y0, z + r0 * MathF.Sin(a0));
                    V(x + r0 * MathF.Cos(a1), y0, z + r0 * MathF.Sin(a1));
                    V(x + r1 * MathF.Cos(a1), y1, z + r1 * MathF.Sin(a1));
                    V(x + r1 * MathF.Cos(a0), y1, z + r1 * MathF.Sin(a0));
                }
            }
            Gl.glEnd();
        }

        void DrawRing(float cx, float cz, float rInner, float rOuter, int segs, float height = 0.02f)
        {
            Gl.glBegin(Gl.GL_QUADS);
            for (int i = 0; i < segs; i++)
            {
                float a0 = (float)(i / (double)segs * Math.PI * 2.0);
                float a1 = (float)((i + 1) / (double)segs * Math.PI * 2.0);
                V(cx + rInner * (float)Math.Cos(a0), height, cz + rInner * (float)Math.Sin(a0));
                V(cx + rOuter * (float)Math.Cos(a0), height, cz + rOuter * (float)Math.Sin(a0));
                V(cx + rOuter * (float)Math.Cos(a1), height, cz + rOuter * (float)Math.Sin(a1));
                V(cx + rInner * (float)Math.Cos(a1), height, cz + rInner * (float)Math.Sin(a1));
            }
            Gl.glEnd();
        }

        // ---- Pieces ----
        void DrawPieces(ChessGame game)
        {
            bool whitePortals = animation?.WhitePortalsBefore ?? game.ArePortalsActive(Color.White);
            bool blackPortals = animation?.BlackPortalsBefore ?? game.ArePortalsActive(Color.Black);
            for (int c = 0; c < COLS; c++)
                for (int r = 0; r < ROWS; r++)
                {
                    var infiltree = game.GetInfiltree(c, r);
                    if (infiltree.Type != PieceType.None && !(animation != null && animation.Move.MovesInfiltree && animation.Move.To.Equals(new Pos(c, r))))
                        DrawInfiltreeRing(c, r, infiltree.Color, infiltree.Color == Color.White ? whitePortals : blackPortals);
                    var p = game.GetOccupant(c, r);
                    if (p.Type == PieceType.None || (animation != null && !animation.Move.MovesInfiltree && animation.Move.To.Equals(new Pos(c, r))) ||
                        (animation != null && animation.Move.IsCastle && animation.RookTo.Equals(new Pos(c, r)))) continue;
                    DrawAnimatedPiece(p, new(c, r));
                }
            DrawMoveAnimation(whitePortals, blackPortals);

            // Highlight selected square + legal moves (drawn after pieces)
            if (_selected != null)
            {
                float x = _selected.Value.Col - (COLS - 1) / 2f;
                float z = _selected.Value.Row - (ROWS - 1) / 2f;
                Gl.glColor3f(1.0f, 0.95f, 0.3f);
                DrawRing(x, z, 0.455f, 0.49f, 32, 0.04f);
            }

            if (_legalTargets != null)
            {
                Gl.glColor3f(0.3f, 1.0f, 0.5f);
                foreach (var t in _legalTargets)
                {
                    float x = t.Col - (COLS - 1) / 2f;
                    float z = t.Row - (ROWS - 1) / 2f;
                    DrawRing(x, z, 0.30f, 0.45f, 20, 0.03f);
                }
            }
        }

        public void SetSelection(Pos? sel, List<Pos> targets)
        {
            _selected = sel;
            _legalTargets = targets;
        }

        // ---- Piece shapes (all sit on y=0 base) ----
        void DrawPawn(float x, float z)
        {
            DrawStem(x, z, 0.43f, 0.24f);
            DrawSphere(x, 0.59f, z, 0.17f, 16, 24);
        }

        void DrawRook(float x, float z)
        {
            DrawLathe(x, z, new[] { (0.28f, 0f), (0.30f, 0.07f), (0.24f, 0.14f), (0.19f, 0.22f),
                (0.18f, 0.62f), (0.26f, 0.67f), (0.26f, 0.77f) });
            for (int i = 0; i < 4; i++)
            {
                float a = i * MathF.PI / 2;
                DrawBox(x + 0.18f * MathF.Cos(a), z + 0.18f * MathF.Sin(a), 0.14f, 0.14f, 0.14f, 0.76f);
            }
        }

        void DrawKnight(float x, float z)
        {
            DrawLathe(x, z, new[] { (0.27f, 0f), (0.29f, 0.07f), (0.24f, 0.14f), (0.17f, 0.21f) });
            DrawBox(x, z + 0.025f, 0.23f, 0.49f, 0.26f, 0.2f);
            DrawBox(x, z - 0.10f, 0.26f, 0.23f, 0.43f, 0.64f);
            DrawBox(x, z - 0.28f, 0.22f, 0.13f, 0.20f, 0.6f);
            DrawBox(x - 0.08f, z + 0.015f, 0.07f, 0.17f, 0.08f, 0.85f);
            DrawBox(x + 0.08f, z + 0.015f, 0.07f, 0.17f, 0.08f, 0.85f);
        }

        void DrawBishop(float x, float z)
        {
            DrawStem(x, z, 0.62f, 0.28f);
            DrawLathe(x, z, new[] { (0.13f, 0.61f), (0.21f, 0.75f), (0.18f, 0.87f), (0.02f, 1.08f) });
            DrawSphere(x, 1.08f, z, 0.045f, 10, 16);
        }

        void DrawQueen(float x, float z)
        {
            DrawStem(x, z, 0.74f, 0.30f);
            DrawLathe(x, z, new[] { (0.13f, 0.73f), (0.25f, 0.91f), (0.23f, 0.96f) });
            for (int i = 0; i < 6; i++)
            {
                float a = i * MathF.Tau / 6;
                DrawSphere(x + 0.20f * MathF.Cos(a), 1.0f, z + 0.20f * MathF.Sin(a), 0.055f, 8, 12);
            }
            DrawSphere(x, 1.02f, z, 0.08f, 12, 16);
        }

        void DrawKing(float x, float z)
        {
            DrawStem(x, z, 0.82f, 0.31f);
            DrawSphere(x, 0.9f, z, 0.15f, 16, 24);
            DrawBox(x, z, 0.075f, 0.28f, 0.075f, 1.0f);
            DrawBox(x, z, 0.27f, 0.075f, 0.075f, 1.13f);
        }

        void DrawStem(float x, float z, float height, float foot)
        {
            DrawLathe(x, z, new[] { (foot * 0.9f, 0f), (foot, 0.05f), (foot, 0.09f),
                (foot * 0.80f, 0.15f), (foot * 0.64f, height * 0.43f),
                (foot * 0.40f, height * 0.82f), (foot * 0.65f, height * 0.89f), (foot * 0.65f, height) });
        }

        void DrawLathe(float x, float z, (float radius, float y)[] profile)
        {
            Gl.glBegin(Gl.GL_QUADS);
            for (int band = 0; band < profile.Length - 1; band++)
            {
                var lower = profile[band];
                var upper = profile[band + 1];
                float dy = upper.y - lower.y, dr = upper.radius - lower.radius;
                for (int i = 0; i < 32; i++)
                {
                    float a0 = i * MathF.Tau / 32, a1 = (i + 1) * MathF.Tau / 32;
                    Shade(dy * MathF.Cos(a0), -dr, dy * MathF.Sin(a0));
                    V(x + lower.radius * MathF.Cos(a0), lower.y, z + lower.radius * MathF.Sin(a0));
                    Shade(dy * MathF.Cos(a1), -dr, dy * MathF.Sin(a1));
                    V(x + lower.radius * MathF.Cos(a1), lower.y, z + lower.radius * MathF.Sin(a1));
                    V(x + upper.radius * MathF.Cos(a1), upper.y, z + upper.radius * MathF.Sin(a1));
                    Shade(dy * MathF.Cos(a0), -dr, dy * MathF.Sin(a0));
                    V(x + upper.radius * MathF.Cos(a0), upper.y, z + upper.radius * MathF.Sin(a0));
                }
            }
            Gl.glEnd();
            var top = profile[profile.Length - 1];
            Shade(0, 1, 0);
            DrawCircle(x, z, top.radius, top.y, 32);
        }

        // ---- Geometry primitives ----
        void DrawCircle(float x, float z, float radius, float y, int segs)
        {
            Gl.glBegin(Gl.GL_POLYGON);
            for (int i = 0; i < segs; i++)
            {
                float a = (float)(i / (double)segs * Math.PI * 2.0);
                V(x + radius * (float)Math.Cos(a), y, z + radius * (float)Math.Sin(a));
            }
            Gl.glEnd();
        }

        void DrawBox(float x, float z, float w, float h, float d, float yBase)
        {
            float y0 = yBase, y1 = yBase + h;
            float x0 = x - w / 2f, x1 = x + w / 2f;
            float z0 = z - d / 2f, z1 = z + d / 2f;

            Gl.glBegin(Gl.GL_QUADS);
            // top
            Shade(0, 1, 0);
            V(x0, y1, z0); V(x1, y1, z0); V(x1, y1, z1); V(x0, y1, z1);
            // bottom
            Shade(0, -1, 0);
            V(x0, y0, z0); V(x1, y0, z0); V(x1, y0, z1); V(x0, y0, z1);
            // front (z+)
            Shade(0, 0, 1);
            V(x0, y0, z1); V(x1, y0, z1); V(x1, y1, z1); V(x0, y1, z1);
            // back (z-)
            Shade(0, 0, -1);
            V(x0, y0, z0); V(x1, y0, z0); V(x1, y1, z0); V(x0, y1, z0);
            // right (x+)
            Shade(1, 0, 0);
            V(x1, y0, z0); V(x1, y0, z1); V(x1, y1, z1); V(x1, y1, z0);
            // left (x-)
            Shade(-1, 0, 0);
            V(x0, y0, z0); V(x0, y0, z1); V(x0, y1, z1); V(x0, y1, z0);
            Gl.glEnd();
        }

        void DrawSphere(float x, float y, float z, float radius, int lat, int lon)
        {
            Gl.glBegin(Gl.GL_TRIANGLES);
            for (int i = 0; i < lat; i++)
            {
                float t0 = (float)(i / (double)lat * Math.PI);
                float t1 = (float)((i + 1) / (double)lat * Math.PI);
                for (int j = 0; j < lon; j++)
                {
                    float l0 = (float)(j / (double)lon * Math.PI * 2.0);
                    float l1 = (float)((j + 1) / (double)lon * Math.PI * 2.0);
                    SphereVertex(x, y, z, radius, t0, l0);
                    SphereVertex(x, y, z, radius, t0, l1);
                    SphereVertex(x, y, z, radius, t1, l1);
                    SphereVertex(x, y, z, radius, t0, l0);
                    SphereVertex(x, y, z, radius, t1, l1);
                    SphereVertex(x, y, z, radius, t1, l0);
                }
            }
            Gl.glEnd();
        }

        void SphereVertex(float x, float y, float z, float radius, float latitude, float longitude)
        {
            float nx = MathF.Sin(latitude) * MathF.Cos(longitude), ny = MathF.Cos(latitude), nz = MathF.Sin(latitude) * MathF.Sin(longitude);
            Shade(nx, ny, nz);
            V(x + radius * nx, y + radius * ny, z + radius * nz);
        }

        // ---- Raycast: screen pixel -> visible piece, then board square ----
        public Pos? Pick(int mouseX, int mouseY, ChessGame game = null)
        {
            if (mouseX < 0 || mouseY < 0 || mouseX >= winW || mouseY >= winH) return null;

            float[] eye = CameraPosition();
            float[] proj = Mat4.Perspective((float)Math.PI / 5.0f, (float)winW / winH, 0.1f, 200f);
            float[] view = Mat4.LookAt(eye[0], eye[1], eye[2], targetX, targetY, targetZ, 0, 1, 0);
            float[] invView = Inverse(view);

            float ndcX = (2.0f * mouseX / winW) - 1.0f;
            float ndcY = 1.0f - (2.0f * mouseY / winH);
            // camera-space point on the ray (eye is at origin in camera space).
            // invProj * [ndcX, ndcY, 0.5, 1]  (column-major matrix * column vector)
            float[] ip = Inverse(proj);
            float dx = ip[0] * ndcX + ip[4] * ndcY + ip[8] * 0.5f + ip[12];
            float dy = ip[1] * ndcX + ip[5] * ndcY + ip[9] * 0.5f + ip[13];
            float dz = ip[2] * ndcX + ip[6] * ndcY + ip[10] * 0.5f + ip[14];

            // direction into world: dir_world = invView * [dx,dy,dz,0]
            float wx = invView[0] * dx + invView[4] * dy + invView[8] * dz;
            float wy = invView[1] * dx + invView[5] * dy + invView[9] * dz;
            float wz = invView[2] * dx + invView[6] * dy + invView[10] * dz;

            // A click on a tall piece projects onto a different square at board height.
            // Resolve visible occupants first; an underlying Infiltree is never selected
            // in place of its occupant. Empty rings still use the board-plane fallback.
            if (game != null)
            {
                Pos? hit = null;
                float closest = float.PositiveInfinity;
                for (int col = 0; col < game.Cols; col++)
                    for (int row = 0; row < game.Rows; row++)
                    {
                        var piece = game.GetOccupant(col, row);
                        if (piece.Type == PieceType.None) continue;
                        var (radius, height) = piece.Type switch
                        {
                            PieceType.Pawn => (0.24f, 0.76f),
                            PieceType.Rook => (0.30f, 0.90f),
                            PieceType.Knight => (0.29f, 1.02f),
                            PieceType.Bishop => (0.28f, 1.125f),
                            PieceType.Queen => (0.30f, 1.10f),
                            PieceType.King => (0.31f, 1.28f),
                            _ => (0f, 0f)
                        };
                        if (height == 0) continue;
                        float x = col - (COLS - 1) / 2f, z = row - (ROWS - 1) / 2f;
                        // Generous body bounds match the rendered silhouettes, including the knight's muzzle.
                        float minZ = z - (piece.Type == PieceType.Knight ? 0.38f : radius);
                        if (RayBox(eye, wx, wy, wz, x - radius, x + radius, 0, height, minZ, z + radius, out float distance) &&
                            distance < closest)
                        {
                            closest = distance;
                            hit = new Pos(col, row);
                        }
                    }
                if (hit.HasValue) return hit;
            }

            if (Math.Abs(wy) < 1e-6f) return null;
            float t = -eye[1] / wy;
            if (t <= 0) return null;
            float hitX = eye[0] + wx * t;
            float hitZ = eye[2] + wz * t;

            int c = (int)Math.Floor(hitX + COLS / 2.0f);
            int r = (int)Math.Floor(hitZ + ROWS / 2.0f);
            if (c < 0 || c >= COLS || r < 0 || r >= ROWS) return null;
            return new Pos(c, r);
        }

        static bool RayBox(float[] eye, float dx, float dy, float dz,
            float minX, float maxX, float minY, float maxY, float minZ, float maxZ, out float distance)
        {
            float near = 0, far = float.PositiveInfinity;
            bool IntersectAxis(float origin, float direction, float min, float max)
            {
                if (MathF.Abs(direction) < 1e-8f) return origin >= min && origin <= max;
                float first = (min - origin) / direction, last = (max - origin) / direction;
                if (first > last) (first, last) = (last, first);
                near = MathF.Max(near, first);
                far = MathF.Min(far, last);
                return near <= far;
            }
            bool hit = IntersectAxis(eye[0], dx, minX, maxX) && IntersectAxis(eye[1], dy, minY, maxY) &&
                IntersectAxis(eye[2], dz, minZ, maxZ);
            distance = near;
            return hit;
        }

        // ---- Screenshot (self-contained PNG writer; SDL surface/PNG APIs may be missing) ----
        public void SaveScreenshot(string path)
        {
            int w = winW, h = winH;
            var buf = new byte[checked(w * h * 3)];
            var alignment = new int[1];
            Gl.glGetIntegerv(Gl.GL_PACK_ALIGNMENT, alignment);
            GCHandle pin = GCHandle.Alloc(buf, GCHandleType.Pinned);
            try
            {
                Gl.glPixelStorei(Gl.GL_PACK_ALIGNMENT, 1); // RGB rows need not be multiples of four bytes.
                Gl.glReadPixels(0, 0, w, h, Gl.GL_RGB, Gl.GL_UNSIGNED_BYTE, pin.AddrOfPinnedObject());
            }
            finally
            {
                pin.Free();
                Gl.glPixelStorei(Gl.GL_PACK_ALIGNMENT, alignment[0]);
            }

            // OpenGL reads bottom-up; PNG scanlines run top-down.
            int stride = w * 3;
            var row = new byte[stride];
            for (int y = 0; y < h / 2; y++)
            {
                int top = y * stride, bottom = (h - 1 - y) * stride;
                Buffer.BlockCopy(buf, top, row, 0, stride);
                Buffer.BlockCopy(buf, bottom, buf, top, stride);
                Buffer.BlockCopy(row, 0, buf, bottom, stride);
            }

            PngWriter.WriteRgb(path, w, h, buf);
        }

        // ---- Vertex helper: transform world-space vertex by the combined proj*view matrix and
        //     emit CLIP-SPACE coordinates (x,y,z,w) via glVertex4f. The GPU performs perspective
        //     division and clipping, which keeps interpolation perspective-correct (pre-dividing
        //     on the CPU warped large quads when zooming). ----
        void V(float x, float y, float z)
        {
            x = modelX + (x - modelX) * modelScale;
            z = modelZ + (z - modelZ) * modelScale;
            y = y * modelScale + modelHeight;
            Gl.glVertex4f(
                _m[0] * x + _m[4] * y + _m[8]  * z + _m[12],
                _m[1] * x + _m[5] * y + _m[9]  * z + _m[13],
                _m[2] * x + _m[6] * y + _m[10] * z + _m[14],
                _m[3] * x + _m[7] * y + _m[11] * z + _m[15]);
        }

        // ---- Matrix helpers (local) ----
        static float[] Multiply(float[] a, float[] b)
        {
            var m = new float[16];
            for (int i = 0; i < 4; i++)
                for (int j = 0; j < 4; j++)
                {
                    float s = 0f;
                    for (int k = 0; k < 4; k++) s += a[i * 4 + k] * b[k * 4 + j];
                    m[i * 4 + j] = s;
                }
            return m;
        }

        static float[] Inverse(float[] m)
        {
            var c = new float[16];
            for (int i = 0; i < 4; i++)
                for (int j = 0; j < 4; j++)
                    c[i * 4 + j] = Cofactor(m, i, j);

            var inv = new float[16];
            for (int i = 0; i < 4; i++)
                for (int j = 0; j < 4; j++)
                    inv[i * 4 + j] = c[j * 4 + i];

            float det = m[0] * c[0] + m[1] * c[1] + m[2] * c[2] + m[3] * c[3];
            if (Math.Abs(det) < 1e-9f) throw new InvalidOperationException("Camera matrix is singular.");
            for (int i = 0; i < 16; i++) inv[i] /= det;
            return inv;
        }

        static float Cofactor(float[] m, int r, int c)
        {
            var minor = new float[9];
            int idx = 0;
            for (int i = 0; i < 4; i++)
            {
                if (i == r) continue;
                for (int j = 0; j < 4; j++)
                {
                    if (j == c) continue;
                    minor[idx++] = m[i * 4 + j];
                }
            }

            float det =
                minor[0] * (minor[4] * minor[8] - minor[5] * minor[7])
              - minor[1] * (minor[3] * minor[8] - minor[5] * minor[6])
              + minor[2] * (minor[3] * minor[7] - minor[4] * minor[6]);

            return ((r + c) % 2 == 0) ? det : -det;
        }
    }
}
