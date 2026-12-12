using System;
using System.Runtime.InteropServices;

namespace CovertChess
{
    // P/Invoke bindings for SDL2 (lib/SDL2.dll).
    public static class Sdl
    {
        const string Dll = "SDL2";

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        public static extern int SDL_Init(uint flags);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        public static extern IntPtr SDL_CreateWindow(
            string title, int x, int y, int w, int h, uint flags);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        public static extern IntPtr SDL_GL_CreateContext(IntPtr window);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        public static extern int SDL_GL_MakeCurrent(IntPtr window, IntPtr context);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        public static extern int SDL_GL_SetAttribute(int attribute, int value);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        public static extern int SDL_GL_GetAttribute(int attribute, out int value);

        public const int SDL_GL_MULTISAMPLEBUFFERS = 13;
        public const int SDL_GL_MULTISAMPLESAMPLES = 14;

        // Multisampling is a framebuffer property: request it before creating
        // the window, and recreate both window and context when falling back.
        public static (IntPtr Window, IntPtr Context, int Samples) CreateGlWindow(
            string title, int x, int y, int width, int height, uint flags)
        {
            string error = "No OpenGL framebuffer available";
            foreach (int samples in new[] { 8, 4, 2, 0 })
            {
                if (SDL_GL_SetAttribute(SDL_GL_MULTISAMPLEBUFFERS, samples > 0 ? 1 : 0) != 0 ||
                    SDL_GL_SetAttribute(SDL_GL_MULTISAMPLESAMPLES, samples) != 0)
                {
                    error = Error;
                    continue;
                }
                IntPtr window = SDL_CreateWindow(title, x, y, width, height, flags | SDL_WINDOW_OPENGL);
                if (window == IntPtr.Zero) { error = Error; continue; }
                IntPtr context = SDL_GL_CreateContext(window);
                if (context != IntPtr.Zero && SDL_GL_MakeCurrent(window, context) == 0)
                {
                    int actualSamples = 0;
                    if (SDL_GL_GetAttribute(SDL_GL_MULTISAMPLEBUFFERS, out int buffers) == 0 && buffers > 0 &&
                        SDL_GL_GetAttribute(SDL_GL_MULTISAMPLESAMPLES, out int actual) == 0)
                        actualSamples = actual;
                    return (window, context, actualSamples);
                }
                error = Error;
                if (context != IntPtr.Zero) SDL_GL_DeleteContext(context);
                SDL_DestroyWindow(window);
            }
            throw new InvalidOperationException("Failed to create OpenGL window: " + error);
        }

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        public static extern void SDL_PumpEvents();

        // Event buffer is a native 56-byte block; we read fields via Marshal.
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        public static extern int SDL_PollEvent(IntPtr e);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        public static extern void SDL_GL_SwapWindow(IntPtr window);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        public static extern uint SDL_GetTicks();

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        public static extern void SDL_Delay(uint ms);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        public static extern void SDL_Quit();

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        public static extern void SDL_GL_DeleteContext(IntPtr context);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        public static extern void SDL_DestroyWindow(IntPtr window);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        public static extern void SDL_GetWindowSize(IntPtr window, out int w, out int h);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        public static extern void SDL_GL_GetDrawableSize(IntPtr window, out int w, out int h);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        public static extern void SDL_SetWindowTitle(IntPtr window, [MarshalAs(UnmanagedType.LPUTF8Str)] string title);

        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)]
        static extern IntPtr SDL_GetError();

        public static string Error => Marshal.PtrToStringUTF8(SDL_GetError());

        // ---- Constants ----
        public const uint SDL_INIT_VIDEO = 0x00000020;
        public const uint SDL_WINDOW_OPENGL = 0x00000002;
        public const uint SDL_WINDOW_RESIZABLE = 0x00000020;

        // Event types (from SDL_events.h)
        public const uint SDL_QUIT = 0x100;
        public const uint SDL_WINDOWEVENT = 0x200;
        public const uint SDL_KEYDOWN = 0x300;
        public const uint SDL_KEYUP = 0x301;
        public const uint SDL_MOUSEMOTION = 0x400;
        public const uint SDL_MOUSEBUTTONDOWN = 0x401;
        public const uint SDL_MOUSEBUTTONUP = 0x402;
        public const uint SDL_MOUSEWHEEL = 0x403;

        // Window event IDs (SDL_WindowEventID)
        public const int SDL_WINDOWEVENT_RESIZED = 5;
        public const int SDL_WINDOWEVENT_SIZE_CHANGED = 6;

        // Key unicode values
        public const int KEY_R = 'r';
        public const int KEY_S = 's';
        public const int KEY_H = 'h';
        public const int KEY_ESCAPE = 27;
        public const int KEY_PAGEUP = 1073741899;
        public const int KEY_PAGEDOWN = 1073741902;
        public const int KEY_HOME = 1073741898;
        public const int KEY_END = 1073741901;

        // Mouse buttons
        public const int MOUSE_LEFT = 1;
        public const int MOUSE_MIDDLE = 2;
        public const int MOUSE_RIGHT = 3;

        /// <summary>
        /// Wraps a native 56-byte SDL_Event buffer. Fields are read at their known x64 offsets.
        /// Several fields share an offset but mean different things per event type, so the
        /// main loop must interpret them based on <see cref="Type"/>.
        /// </summary>
        public sealed class SdlEvent : IDisposable
        {
            public IntPtr buf;

            // Common: type=0, timestamp=4, windowID=8, which=12
            public uint Type => (uint)Marshal.ReadInt32(buf, 0);
            public uint WindowId => (uint)Marshal.ReadInt32(buf, 8);
            public int Which => Marshal.ReadInt32(buf, 12);

            // Mouse button & motion: x=20, y=24 (Sint32)
            public int X => Marshal.ReadInt32(buf, 20);
            public int Y => Marshal.ReadInt32(buf, 24);
            public uint MotionState => (uint)Marshal.ReadInt32(buf, 16);
            public int XRel => Marshal.ReadInt32(buf, 28);
            public int YRel => Marshal.ReadInt32(buf, 32);

            // Mouse BUTTON events only: button=16, state=17, clicks=18
            public byte Button => Marshal.ReadByte(buf, 16);
            public byte State => Marshal.ReadByte(buf, 17);
            public byte Clicks => Marshal.ReadByte(buf, 18);

            // Mouse WHEEL events only: x=16, y=20 (Sint32 scroll amounts)
            public int WheelX => Marshal.ReadInt32(buf, 16);
            public int WheelY => Marshal.ReadInt32(buf, 20);
            public bool WheelFlipped => Marshal.ReadInt32(buf, 24) == 1;

            // SDL2 keysym starts at 16: scancode=16, sym=20; repeat belongs to the event.
            public int Keycode => Marshal.ReadInt32(buf, 20);
            public bool KeyRepeat => Marshal.ReadByte(buf, 13) != 0;

            // Window events only: event=12, data1=16, data2=20
            public byte WindowEventId => Marshal.ReadByte(buf, 12);
            public int WindowData1 => Marshal.ReadInt32(buf, 16);
            public int WindowData2 => Marshal.ReadInt32(buf, 20);

            public static SdlEvent Create()
            {
                return new SdlEvent { buf = Marshal.AllocHGlobal(56) };
            }

            public void Dispose()
            {
                if (buf != IntPtr.Zero) Marshal.FreeHGlobal(buf);
                buf = IntPtr.Zero;
            }
        }

        public static bool Init() => SDL_Init(SDL_INIT_VIDEO) >= 0;
    }
}

