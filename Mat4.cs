using System;

namespace CovertChess
{
    // Minimal 4x4 column-major matrix math for OpenGL (projection + view).
    public static class Mat4
    {
        public static float[] Identity() => new float[16] { 1,0,0,0, 0,1,0,0, 0,0,1,0, 0,0,0,1 };

        // fovYRad in radians.
        public static float[] Perspective(float fovYRad, float aspect, float near, float far)
        {
            var m = new float[16];
            float f = 1f / (float)Math.Tan(fovYRad * 0.5f);
            m[0] = f / aspect;
            m[5] = f;
            m[10] = -(far + near) / (far - near);
            m[11] = -1f;
            m[14] = -2f * near * far / (far - near);
            return m;
        }

        // Returns the view matrix that looks from eye toward target with up vector.
        public static float[] LookAt(float ex, float ey, float ez, float tx, float ty, float tz, float ux, float uy, float uz)
        {
            float fx = tx - ex, fy = ty - ey, fz = tz - ez;
            float fl = (float)Math.Sqrt(fx * fx + fy * fy + fz * fz);
            fx /= fl; fy /= fl; fz /= fl;

            float rx = fy * uz - fz * uy;
            float ry = fz * ux - fx * uz;
            float rz = fx * uy - fy * ux;
            float rl = (float)Math.Sqrt(rx * rx + ry * ry + rz * rz);
            rx /= rl; ry /= rl; rz /= rl;

            float upx = ry * fz - rz * fy;
            float upy = rz * fx - rx * fz;
            float upz = rx * fy - ry * fx;

            var m = new float[16];
            // Column-major storage (matches GL and Perspective). The view matrix rows are
            // [right, up, -forward] with translations [-r·e, -u·e, +f·e]: a point on the
            // optical axis must map to (0, 0, -distance) so it projects through the center.
            m[0] = rx;  m[4] = ry;  m[8]  = rz;   m[12] = -(rx * ex + ry * ey + rz * ez);
            m[1] = upx; m[5] = upy; m[9]  = upz;  m[13] = -(upx * ex + upy * ey + upz * ez);
            m[2] = -fx; m[6] = -fy; m[10] = -fz;  m[14] = (fx * ex + fy * ey + fz * ez);
            m[3] = 0;   m[7] = 0;   m[11] = 0;    m[15] = 1f;
            return m;
        }
    }
}
