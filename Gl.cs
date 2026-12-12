using System;
using System.Runtime.InteropServices;

namespace CovertChess
{
    // OpenGL fixed-function pipeline (GL 1.x/2.0 compatible).
    // Prefer DLL exports for GL 1.1. Query the driver only for extension functions.
    public static class Gl
    {
        const string Dll = "opengl32.dll";

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr LoadLibrary(string lpLibName);

        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, ExactSpelling = true)]
        static extern IntPtr GetProcAddress(IntPtr hModule, string procName);

        [DllImport(Dll)]
        static extern IntPtr wglGetProcAddress(string procName);

        static IntPtr _lib;
        static bool _init;

        static void Init()
        {
            if (_init) return;
            _lib = LoadLibrary(Dll);
            if (_lib == IntPtr.Zero)
                throw new DllNotFoundException($"Could not load {Dll}");
            _init = true;
        }

        static IntPtr Resolve(string name)
        {
            Init();
            IntPtr p = GetProcAddress(_lib, name);
            if (p != IntPtr.Zero) return p;
            p = wglGetProcAddress(name);
            if (p != IntPtr.Zero && p != new IntPtr(1) && p != new IntPtr(2) &&
                p != new IntPtr(3) && p != new IntPtr(-1)) return p;
            throw new EntryPointNotFoundException($"Unable to find entry point named '{name}' in DLL '{Dll}'");
        }

        static T Resolve<T>(string name) where T : Delegate
        {
            return Marshal.GetDelegateForFunctionPointer<T>(Resolve(name));
        }

        // ---- delegate types ----
        delegate void FuncVoid();
        delegate void FuncUint(uint a);
        delegate void FuncByte(byte a);
        delegate void FuncFloat(float a);
        delegate void FuncFloat2(float a, float b);
        delegate void FuncFloat3(float a, float b, float c);
        delegate void FuncFloat4(float a, float b, float c, float d);
        delegate void FuncInt4(int a, int b, int c, int d);
        delegate void FuncUintInt(uint name, int value);
        delegate void FuncUint2(uint first, uint second);
        delegate void FuncFloatArray(float[] m);
        delegate void FuncReadPixels(int x, int y, int width, int height, uint format, uint type, IntPtr buffer);
        delegate IntPtr FuncIntPtr(uint name);
        delegate uint FuncError();
        delegate void FuncTextureIds(int count, ref uint texture);
        delegate void FuncTextureParameter(uint target, uint name, int value);
        delegate void FuncTextureImage(uint target, int level, int internalFormat, int width, int height, int border, uint format, uint type, IntPtr data);
        static FuncTextureIds _glGenTextures, _glDeleteTextures;
        static FuncUint2 _glBindTexture;
        static FuncTextureParameter _glTexParameteri;
        static FuncTextureImage _glTexImage2D;
        static FuncFloat2 _glTexCoord2f;
        public static void glGenTextures(int count, ref uint texture)
        { if (_glGenTextures == null) _glGenTextures = Resolve<FuncTextureIds>("glGenTextures"); _glGenTextures(count, ref texture); }
        public static void glDeleteTextures(int count, ref uint texture)
        { if (_glDeleteTextures == null) _glDeleteTextures = Resolve<FuncTextureIds>("glDeleteTextures"); _glDeleteTextures(count, ref texture); }
        public static void glBindTexture(uint target, uint texture)
        { if (_glBindTexture == null) _glBindTexture = Resolve<FuncUint2>("glBindTexture"); _glBindTexture(target, texture); }
        public static void glTexParameteri(uint target, uint name, int value)
        { if (_glTexParameteri == null) _glTexParameteri = Resolve<FuncTextureParameter>("glTexParameteri"); _glTexParameteri(target, name, value); }
        public static void glTexImage2D(uint target, int level, int internalFormat, int width, int height, int border, uint format, uint type, IntPtr data)
        { if (_glTexImage2D == null) _glTexImage2D = Resolve<FuncTextureImage>("glTexImage2D"); _glTexImage2D(target, level, internalFormat, width, height, border, format, type, data); }
        public static void glTexCoord2f(float x, float y)
        { if (_glTexCoord2f == null) _glTexCoord2f = Resolve<FuncFloat2>("glTexCoord2f"); _glTexCoord2f(x, y); }
        static FuncError _glGetError;
        public static uint glGetError()
        { if (_glGetError == null) _glGetError = Resolve<FuncError>("glGetError"); return _glGetError(); }

        // ---- cached delegates (resolved lazily on first use) ----
        static FuncInt4 _glViewport;
        static FuncFloat4 _glClearColor;
        static FuncUint _glClear;
        static FuncUint _glEnable;
        static FuncUint _glDisable;
        static FuncUint _glDepthFunc;
        static FuncByte _glDepthMask;
        static FuncInt4 _glScissor;
        static FuncUint _glMatrixMode;
        static FuncVoid _glLoadIdentity;
        static FuncFloatArray _glMultMatrix;
        static FuncFloat3 _glTranslatef;
        static FuncFloat3 _glScalef;
        static FuncUint _glBegin;
        static FuncVoid _glEnd;
        static FuncFloat3 _glVertex3f;
        static FuncFloat4 _glVertex4f;
        static FuncFloat3 _glColor3f;
        static FuncFloat4 _glColor4f;
        static FuncUint2 _glBlendFunc;
        static FuncFloat _glLineWidth;
        static FuncReadPixels _glReadPixels;
        static FuncUintInt _glPixelStorei;

        public static void glPixelStorei(uint name, int value)
        { if (_glPixelStorei == null) _glPixelStorei = Resolve<FuncUintInt>("glPixelStorei"); _glPixelStorei(name, value); }

        public static void glViewport(int x, int y, int width, int height)
        { if (_glViewport == null) _glViewport = Resolve<FuncInt4>("glViewport"); _glViewport(x, y, width, height); }
        public static void glClearColor(float r, float g, float b, float a)
        { if (_glClearColor == null) _glClearColor = Resolve<FuncFloat4>("glClearColor"); _glClearColor(r, g, b, a); }
        public static void glClear(uint mask)
        { if (_glClear == null) _glClear = Resolve<FuncUint>("glClear"); _glClear(mask); }
        public static void glEnable(uint name)
        { if (_glEnable == null) _glEnable = Resolve<FuncUint>("glEnable"); _glEnable(name); }
        public static void glDisable(uint name)
        { if (_glDisable == null) _glDisable = Resolve<FuncUint>("glDisable"); _glDisable(name); }
        public static void glDepthFunc(uint mode)
        { if (_glDepthFunc == null) _glDepthFunc = Resolve<FuncUint>("glDepthFunc"); _glDepthFunc(mode); }
        public static void glDepthMask(byte on)
        { if (_glDepthMask == null) _glDepthMask = Resolve<FuncByte>("glDepthMask"); _glDepthMask(on); }
        public static void glScissor(int x, int y, int width, int height)
        { if (_glScissor == null) _glScissor = Resolve<FuncInt4>("glScissor"); _glScissor(x, y, width, height); }
        public static void glMatrixMode(uint target)
        { if (_glMatrixMode == null) _glMatrixMode = Resolve<FuncUint>("glMatrixMode"); _glMatrixMode(target); }
        public static void glLoadIdentity()
        { if (_glLoadIdentity == null) _glLoadIdentity = Resolve<FuncVoid>("glLoadIdentity"); _glLoadIdentity(); }
        public static void glMultMatrix(float[] m)
        { if (_glMultMatrix == null) _glMultMatrix = Resolve<FuncFloatArray>("glMultMatrix"); _glMultMatrix(m); }
        public static void glTranslatef(float x, float y, float z)
        { if (_glTranslatef == null) _glTranslatef = Resolve<FuncFloat3>("glTranslatef"); _glTranslatef(x, y, z); }
        public static void glScalef(float x, float y, float z)
        { if (_glScalef == null) _glScalef = Resolve<FuncFloat3>("glScalef"); _glScalef(x, y, z); }
        public static void glBegin(uint primType)
        { if (_glBegin == null) _glBegin = Resolve<FuncUint>("glBegin"); _glBegin(primType); }
        public static void glEnd()
        { if (_glEnd == null) _glEnd = Resolve<FuncVoid>("glEnd"); _glEnd(); }
        public static void glVertex3f(float x, float y, float z)
        { if (_glVertex3f == null) _glVertex3f = Resolve<FuncFloat3>("glVertex3f"); _glVertex3f(x, y, z); }
        public static void glVertex4f(float x, float y, float z, float w)
        { if (_glVertex4f == null) _glVertex4f = Resolve<FuncFloat4>("glVertex4f"); _glVertex4f(x, y, z, w); }
        public static void glColor3f(float r, float g, float b)
        { if (_glColor3f == null) _glColor3f = Resolve<FuncFloat3>("glColor3f"); _glColor3f(r, g, b); }
        public static void glColor4f(float r, float g, float b, float a)
        { if (_glColor4f == null) _glColor4f = Resolve<FuncFloat4>("glColor4f"); _glColor4f(r, g, b, a); }
        public static void glBlendFunc(uint source, uint destination)
        { if (_glBlendFunc == null) _glBlendFunc = Resolve<FuncUint2>("glBlendFunc"); _glBlendFunc(source, destination); }
        public static void glLineWidth(float width)
        { if (_glLineWidth == null) _glLineWidth = Resolve<FuncFloat>("glLineWidth"); _glLineWidth(width); }
        public static void glReadPixels(int x, int y, int width, int height, uint format, uint type, IntPtr buffer)
        { if (_glReadPixels == null) _glReadPixels = Resolve<FuncReadPixels>("glReadPixels"); _glReadPixels(x, y, width, height, format, type, buffer); }

        static FuncIntPtr _glGetString;
        public static string glGetString(uint name)
        { if (_glGetString == null) _glGetString = Resolve<FuncIntPtr>("glGetString"); IntPtr p = _glGetString(name); return Marshal.PtrToStringAnsi(p); }

        delegate void FuncInt2(uint name, int[] values);
        static FuncInt2 _glGetIntegerv;
        public static void glGetIntegerv(uint name, int[] values)
        { if (_glGetIntegerv == null) _glGetIntegerv = Resolve<FuncInt2>("glGetIntegerv"); _glGetIntegerv(name, values); }

        public const uint GL_VENDOR = 0x1F00;
        public const uint GL_VERSION = 0x1F02;
        public const uint GL_RENDERER = 0x1F03;
        public const uint GL_MAJOR_VERSION = 0x821B;
        public const uint GL_MINOR_VERSION = 0x821C;

        public const uint GL_PROJECTION = 0x1701;
        public const uint GL_MODELVIEW = 0x1700;
        public const uint GL_DEPTH_TEST = 0x0B71;
        public const uint GL_MULTISAMPLE = 0x809D;
        public const uint GL_BLEND = 0x0BE2;
        public const uint GL_SRC_ALPHA = 0x0302;
        public const uint GL_ONE_MINUS_SRC_ALPHA = 0x0303;
        public const uint GL_CULL_FACE = 0x0B44;
        public const uint GL_FRONT_AND_BACK = 0x040C;
        public const uint GL_LESS_EQUAL = 0x0203;
        public const uint GL_DEPTH_BUFFER_BIT = 0x0100;
        public const uint GL_COLOR_BUFFER_BIT = 0x4000;
        public const uint GL_TRIANGLES = 0x0004;
        public const uint GL_QUADS = 0x0007;
        public const uint GL_POLYGON = 0x0009;
        public const uint GL_PACK_ALIGNMENT = 0x0D05;
        public const uint GL_RGB = 0x1907;
        public const uint GL_RGBA = 0x1908;
        public const uint GL_TEXTURE_2D = 0x0DE1;
        public const uint GL_TEXTURE_MIN_FILTER = 0x2801;
        public const uint GL_TEXTURE_MAG_FILTER = 0x2800;
        public const uint GL_TEXTURE_WRAP_S = 0x2802;
        public const uint GL_TEXTURE_WRAP_T = 0x2803;
        public const int GL_LINEAR = 0x2601;
        public const int GL_CLAMP_TO_EDGE = 0x812F;
        public const uint GL_SCISSOR_TEST = 0x0C11;
        public const uint GL_UNSIGNED_BYTE = 0x1401;
    }
}
