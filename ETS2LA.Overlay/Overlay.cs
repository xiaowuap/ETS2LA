// Much of this file is based on the Hexa.NET.ImGui example code. See the relevant example here:
// https://github.com/HexaEngine/Hexa.NET.ImGui/blob/main/Examples/ExampleGLFWOpenGL3/Program.cs

using Hexa.NET.GLFW;
using Hexa.NET.ImGui;
using Hexa.NET.ImPlot;
using Hexa.NET.ImGui.Backends.GLFW;
using Hexa.NET.ImGui.Backends.OpenGL3;
using Hexa.NET.OpenGL;
using HexaGen.Runtime;
using GLFWwindowPtr = Hexa.NET.GLFW.GLFWwindowPtr;

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Numerics;
using Avalonia.Data;

using ETS2LA.Logging;
using ETS2LA.Controls;
using ETS2LA.Overlay.Window;
using ETS2LA.Overlay.AR;
using System.Diagnostics;
using ETS2LA.Game.Telemetry;

namespace ETS2LA.Overlay;

public enum FontStyle
{
    Regular,
    Medium,
    SemiBold,
    Bold
}

public class OverlayHandler
{
#if WINDOWS
    private const int GwlExStyle = -20;
    private const int WsExLayered = 0x00080000;
    private const int WsExTopmost = 0x00000008;
    private const int WsExTransparent = 0x00000020;
    private const int WsExToolWindow = 0x00000080;
    private const int WsPopup = unchecked((int)0x80000000);
    private const int SwShowNoActivate = 4;
    private const byte AcSrcOver = 0;
    private const byte AcSrcAlpha = 1;
    private const int UlwAlpha = 0x00000002;
    private const uint DibRgbColors = 0;
    private const uint BiRgb = 0;
    private const int VkLButton = 0x01;
    private const int VkRButton = 0x02;
    private const int VkMButton = 0x04;

    [StructLayout(LayoutKind.Sequential)]
    private struct Point
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Size
    {
        public int Cx;
        public int Cy;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BlendFunction
    {
        public byte BlendOp;
        public byte BlendFlags;
        public byte SourceConstantAlpha;
        public byte AlphaFormat;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoHeader
    {
        public uint Size;
        public int Width;
        public int Height;
        public ushort Planes;
        public ushort BitCount;
        public uint Compression;
        public uint SizeImage;
        public int XPelsPerMeter;
        public int YPelsPerMeter;
        public uint ClrUsed;
        public uint ClrImportant;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfo
    {
        public BitmapInfoHeader Header;
        public uint Colors;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern nint GetDC(nint hwnd);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int ReleaseDC(nint hwnd, nint hdc);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern nint CreateWindowExW(
        int exStyle,
        string className,
        string windowName,
        int style,
        int x,
        int y,
        int width,
        int height,
        nint parent,
        nint menu,
        nint instance,
        nint param);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyWindow(nint hwnd);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(nint hwnd, int command);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out Point point);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int virtualKey);

    [DllImport("user32.dll", SetLastError = true, EntryPoint = "GetWindowLongPtrW")]
    private static extern nint GetWindowLongPtr(nint hwnd, int index);

    [DllImport("user32.dll", SetLastError = true, EntryPoint = "SetWindowLongPtrW")]
    private static extern nint SetWindowLongPtr(nint hwnd, int index, nint value);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UpdateLayeredWindow(
        nint hwnd,
        nint hdcDst,
        ref Point pptDst,
        ref Size psize,
        nint hdcSrc,
        ref Point pptSrc,
        uint crKey,
        ref BlendFunction pblend,
        uint dwFlags);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern nint CreateCompatibleDC(nint hdc);

    [DllImport("gdi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteDC(nint hdc);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern nint SelectObject(nint hdc, nint obj);

    [DllImport("gdi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteObject(nint obj);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern nint CreateDIBSection(
        nint hdc,
        ref BitmapInfo bmi,
        uint usage,
        out nint bits,
        nint section,
        uint offset);
#endif

    private static readonly Lazy<OverlayHandler> _instance = new(() => new OverlayHandler());
    public static OverlayHandler Current => _instance.Value;

    public ControlDefinition Interact = new ControlDefinition
    {   
        Id = "ETS2LA.Overlay.Interact",
        Name = "Overlay Interaction",
        Description = "When this key is held, the overlay will receive mouse input and allow you to interact with it. NOTE: Interaction with items below the overlay is not possible during this time.",
        DefaultKeybind = "RightAlt",
        Type = ControlType.Boolean
    };

    public ARRenderer AR;
    private OverlaySettings overlaySettings;

    private bool isInteracting = false;
    private float bgOpacityTarget = 0.0f;
    private bool shutdown = false;
    private List<float> frameTimes = new List<float>();
    
    private List<InternalWindow> windows = new();
    public Dictionary<FontStyle, ImFontPtr> Fonts = new Dictionary<FontStyle, ImFontPtr>();

    public bool IsOverlayFocused => isInteracting;
    public float AverageFrameTime => frameTimes.Count > 0 ? frameTimes.Average() : 0f;

    public float OverlayWidth => GLFW.GetVideoMode(GLFW.GetPrimaryMonitor()).Width;
    public float OverlayHeight => GLFW.GetVideoMode(GLFW.GetPrimaryMonitor()).Height;

    private string glslVersion = "#version 150";
    private GLFWwindowPtr glfwWindow;
    private ImGuiContextPtr imGuiContext;
    private ImPlotContextPtr ImPlotContext;
    private ImGuiIOPtr io;
    private GL gl;
#if WINDOWS
    private int windowWidth;
    private int windowHeight;
    private uint layeredFramebuffer;
    private uint layeredTexture;
    private byte[]? layeredReadback;
    private nint screenDc;
    private nint memoryDc;
    private nint dibBitmap;
    private nint oldDibBitmap;
    private nint dibBits;
    private nint layeredWindow;
    private int dibWidth;
    private int dibHeight;
    private bool imguiReady;
    private bool layeredWindowAcceptsInput;
    private bool warnedLayeredWindowFailure;
    private readonly bool[] windowsMouseButtons = new bool[3];
#endif

    public OverlayHandler()
    {
        ControlsBackend.Current.RegisterControl(Interact);
        ControlsBackend.Current.On(Interact.Id, HandleInput);
        overlaySettings = OverlaySettingsHandler.Current.GetSettings();
        OverlaySettingsHandler.Current.OnSettingsUpdated += OnOverlaySettingsUpdated;

        Task.Run(() => RenderLoop());
        
        windows.Add(new ConsoleWindow());
        windows.Add(new OverlayInfoWindow());
        windows.Add(new DemoWindow());
        windows.Add(new StateWindow());
    }

    private void OnOverlaySettingsUpdated(OverlaySettings newSettings)
    {
        overlaySettings = newSettings;
    }

    private void HandleInput(object sender, ControlChangeEventArgs e)
    {
        bool b = (bool)e.NewValue;
        if (b == isInteracting) { return; }
        isInteracting = b;
    }

    private void RenderLoop()
    {
        if(!InitGLFW())
        {
            Logger.Error("Failed to initialize overlay");
            return;
        }
        GLFW.MakeContextCurrent(glfwWindow);
        gl = new GL(new BindingsContext(glfwWindow));

#if WINDOWS
        InitWindowsLayeredOverlay();
#endif
        
        if (!InitImGui())
        {
            Logger.Error("Failed to initialize overlay");
            return;
        }

        Stopwatch fs = Stopwatch.StartNew();
        int targetFramerate = GLFW.GetVideoMode(GLFW.GetPrimaryMonitor()).RefreshRate;
        double interval = 1000.0 / targetFramerate;
        double next = fs.Elapsed.TotalMilliseconds;
        double start = fs.Elapsed.TotalMilliseconds;

        while (GLFW.WindowShouldClose(glfwWindow) == 0 && !shutdown)
        {
            if (overlaySettings.LimitFramerate)
                interval = 1000.0 / overlaySettings.MaxFramerate;
            else
                interval = 1000.0 / targetFramerate;

            start = fs.Elapsed.TotalMilliseconds;
            next += interval;

            Stopwatch InteractionStopwatch = Stopwatch.StartNew();
            if (!isInteracting) 
            { 
                // This has to be called each frame to properly update the flags.
                // For whatever reason they are set back to default. Shouldn't affect
                // performance, it's just weird...
                ImGui.GetPlatformIO().Viewports[0].Flags |= ImGuiViewportFlags.NoInputs;

                # if LINUX
                GLFW.SetWindowAttrib(glfwWindow, GLFW.GLFW_MOUSE_PASSTHROUGH, 1);
                # endif
                
                bgOpacityTarget = 0.0f;
#if WINDOWS
                SetWindowsLayeredOverlayInput(false);
#endif
            }
            else 
            {
                # if LINUX
                GLFW.SetWindowAttrib(glfwWindow, GLFW.GLFW_MOUSE_PASSTHROUGH, 0);
                # endif
                bgOpacityTarget = 0.5f;
#if WINDOWS
                SetWindowsLayeredOverlayInput(true);
#endif
            }
            InteractionStopwatch.Stop();

            Stopwatch PollEventsStopwatch = Stopwatch.StartNew();
            GLFW.PollEvents();
            PollEventsStopwatch.Stop();

            Stopwatch NewFrameStopwatch = Stopwatch.StartNew();
            // Skip rendering if we're minimized, though this should actually
            // never happen for the overlay.
            if (GLFW.GetWindowAttrib(glfwWindow, GLFW.GLFW_ICONIFIED) != 0)
            {
                ImGuiImplGLFW.Sleep(10);
                continue;
            }

            GLFW.MakeContextCurrent(glfwWindow);

            ImGuiImplOpenGL3.NewFrame();
            ImGuiImplGLFW.NewFrame();
#if WINDOWS
            UpdateWindowsLayeredOverlayInput();
#endif
            ImGui.NewFrame();
            NewFrameStopwatch.Stop();

            // The actual rendering is happening here,
            // all other calls are just setup.
            Stopwatch ARStopwatch = Stopwatch.StartNew();
            try { 
                if (AR == null) AR = new ARRenderer(gl);
                bool paused = GameTelemetry.Current.GetCurrentData().paused;
                if (overlaySettings.RenderAR && (!overlaySettings.DontRenderWhenPaused || !paused)) AR.Render(); 
            }
            catch (Exception ex) {
                Logger.Error($"Error in AR rendering: {ex}");
            }
            ARStopwatch.Stop();

            Stopwatch UIRenderStopwatch = Stopwatch.StartNew();
            try { OnUIRender(); }
            catch (Exception ex) {
                Logger.Error($"Error rendering overlay: {ex}");
            }
            UIRenderStopwatch.Stop();
            // ---

            Stopwatch RenderStopwatch = Stopwatch.StartNew();
            ImGui.Render();
            ImDrawDataPtr drawData = ImGui.GetDrawData();

#if WINDOWS
            RenderWindowsLayeredFrame(drawData);
#else
            gl.ClearColor(0f, 0f, 0f, bgOpacityTarget);
            gl.Clear(GLClearBufferMask.ColorBufferBit);
            
            ImGuiImplOpenGL3.RenderDrawData(drawData);
#endif
            RenderStopwatch.Stop();

            Stopwatch UpdatePlatformWindowsStopwatch = Stopwatch.StartNew();
            if ((io.ConfigFlags & ImGuiConfigFlags.ViewportsEnable) != 0)
            {
                ImGui.UpdatePlatformWindows();
                ImGui.RenderPlatformWindowsDefault();
            }
            UpdatePlatformWindowsStopwatch.Stop();

            Stopwatch SwapBuffersStopwatch = Stopwatch.StartNew();
#if WINDOWS
            gl.Flush();
#else
            GLFW.SwapInterval(0); // disable vsync
            GLFW.SwapBuffers(glfwWindow);
#endif
            SwapBuffersStopwatch.Stop();

            double remaining = next - fs.Elapsed.TotalMilliseconds;
            if (remaining > 1.0)
                Thread.Sleep((int)(remaining - 1));
            
            // Busy wait the end
            while (fs.Elapsed.TotalMilliseconds < next)
                Thread.SpinWait(10);
            
            frameTimes.Add((float)(fs.Elapsed.TotalMilliseconds - start));
            if (frameTimes.Count > targetFramerate) { frameTimes.RemoveAt(0); }

            // TODO: There are some lag spikes that can't be explained using the 
            // stopwatches in use here, where are those coming from?
            // if (fs.Elapsed.TotalMilliseconds - start > interval + 20)
            // {
            //     Logger.Warn($"Overlay is running behind! Missed frame time by {fs.Elapsed.TotalMilliseconds - start - interval} ms");
            //     Logger.Warn($"AR rendering took {ARStopwatch.Elapsed.TotalMilliseconds} ms, UI rendering took {UIRenderStopwatch.Elapsed.TotalMilliseconds} ms");
            //     Logger.Warn($"Interaction took {InteractionStopwatch.Elapsed.TotalMilliseconds} ms, PollEvents took {PollEventsStopwatch.Elapsed.TotalMilliseconds} ms, NewFrame took {NewFrameStopwatch.Elapsed.TotalMilliseconds} ms");
            //     Logger.Warn($"Render took {RenderStopwatch.Elapsed.TotalMilliseconds} ms, UpdatePlatformWindows took {UpdatePlatformWindowsStopwatch.Elapsed.TotalMilliseconds} ms, SwapBuffers took {SwapBuffersStopwatch.Elapsed.TotalMilliseconds} ms");
            // }
        }

        ImGuiImplOpenGL3.Shutdown();
        ImGuiImplOpenGL3.SetCurrentContext(null);
        ImGuiImplGLFW.Shutdown();
        ImGuiImplGLFW.SetCurrentContext(null);
        ImGui.DestroyContext();
#if WINDOWS
        CleanupWindowsLayeredOverlay();
#endif
        gl.Dispose();

        // Clean up and terminate GLFW
        GLFW.DestroyWindow(glfwWindow);
        GLFW.Terminate();
    }

#if WINDOWS
    private void InitWindowsLayeredOverlay()
    {
        int exStyle = WsExLayered | WsExTopmost | WsExToolWindow | WsExTransparent;
        layeredWindow = CreateWindowExW(exStyle, "STATIC", "ETS2LA overlay", WsPopup, 1, 1, windowWidth, windowHeight, nint.Zero, nint.Zero, nint.Zero, nint.Zero);
        if (layeredWindow == nint.Zero)
            Logger.Error($"Failed to create Windows layered overlay window. Win32 error: {Marshal.GetLastWin32Error()}");
        else
            ShowWindow(layeredWindow, SwShowNoActivate);

        screenDc = GetDC(nint.Zero);
        if (screenDc != nint.Zero)
            memoryDc = CreateCompatibleDC(screenDc);
    }

    private unsafe void RenderWindowsLayeredFrame(ImDrawDataPtr drawData)
    {
        if (memoryDc == nint.Zero || !EnsureWindowsLayeredBuffers())
        {
            gl.ClearColor(0f, 0f, 0f, bgOpacityTarget);
            gl.Clear(GLClearBufferMask.ColorBufferBit);
            ImGuiImplOpenGL3.RenderDrawData(drawData);
            GLFW.SwapBuffers(glfwWindow);
            return;
        }

        gl.BindFramebuffer(GLFramebufferTarget.Framebuffer, layeredFramebuffer);
        gl.Viewport(0, 0, windowWidth, windowHeight);
        gl.ClearColor(0f, 0f, 0f, bgOpacityTarget);
        gl.Clear(GLClearBufferMask.ColorBufferBit);
        ImGuiImplOpenGL3.RenderDrawData(drawData);

        gl.ReadPixels(0, 0, windowWidth, windowHeight, GLPixelFormat.Rgba, GLPixelType.UnsignedByte, layeredReadback);
        CopyReadbackToDib();
        gl.BindFramebuffer(GLFramebufferTarget.Framebuffer, 0);

        if (layeredWindow == nint.Zero)
            return;

        Point dstPos = new() { X = 1, Y = 1 };
        Size dstSize = new() { Cx = windowWidth, Cy = windowHeight };
        Point srcPos = new();
        BlendFunction blend = new()
        {
            BlendOp = AcSrcOver,
            BlendFlags = 0,
            SourceConstantAlpha = 255,
            AlphaFormat = AcSrcAlpha
        };

        if (!UpdateLayeredWindow(layeredWindow, screenDc, ref dstPos, ref dstSize, memoryDc, ref srcPos, 0, ref blend, UlwAlpha) && !warnedLayeredWindowFailure)
        {
            warnedLayeredWindowFailure = true;
            Logger.Error($"Failed to update Windows layered overlay window. Win32 error: {Marshal.GetLastWin32Error()}");
        }
    }

    private void SetWindowsLayeredOverlayInput(bool acceptsInput)
    {
        if (layeredWindow == nint.Zero || acceptsInput == layeredWindowAcceptsInput)
            return;

        long style = GetWindowLongPtr(layeredWindow, GwlExStyle).ToInt64();
        long nextStyle = acceptsInput ? style & ~WsExTransparent : style | WsExTransparent;
        SetWindowLongPtr(layeredWindow, GwlExStyle, new nint(nextStyle));
        layeredWindowAcceptsInput = acceptsInput;
    }

    private void UpdateWindowsLayeredOverlayInput()
    {
        if (!imguiReady)
            return;

        if (!isInteracting || layeredWindow == nint.Zero)
        {
            io.AddMousePosEvent(-float.MaxValue, -float.MaxValue);
            UpdateWindowsMouseButton(0, false);
            UpdateWindowsMouseButton(1, false);
            UpdateWindowsMouseButton(2, false);
            return;
        }

        if (GetCursorPos(out Point cursor))
            io.AddMousePosEvent(cursor.X - 1, cursor.Y - 1);

        UpdateWindowsMouseButton(0, (GetAsyncKeyState(VkLButton) & 0x8000) != 0);
        UpdateWindowsMouseButton(1, (GetAsyncKeyState(VkRButton) & 0x8000) != 0);
        UpdateWindowsMouseButton(2, (GetAsyncKeyState(VkMButton) & 0x8000) != 0);
    }

    private void UpdateWindowsMouseButton(int button, bool isDown)
    {
        if (windowsMouseButtons[button] == isDown)
            return;

        windowsMouseButtons[button] = isDown;
        io.AddMouseButtonEvent(button, isDown);
    }

    private unsafe bool EnsureWindowsLayeredBuffers()
    {
        if (windowWidth <= 0 || windowHeight <= 0)
            return false;

        if (layeredFramebuffer != 0 && dibWidth == windowWidth && dibHeight == windowHeight)
            return true;

        CleanupWindowsLayeredBuffers();

        layeredTexture = gl.GenTexture();
        gl.BindTexture(GLTextureTarget.Texture2D, layeredTexture);
        gl.TexImage2D(GLTextureTarget.Texture2D, 0, GLInternalFormat.Rgba, windowWidth, windowHeight, 0, GLPixelFormat.Rgba, GLPixelType.UnsignedByte, null);
        gl.TexParameteri(GLTextureTarget.Texture2D, GLTextureParameterName.MinFilter, (int)GLTextureMinFilter.Linear);
        gl.TexParameteri(GLTextureTarget.Texture2D, GLTextureParameterName.MagFilter, (int)GLTextureMagFilter.Linear);

        layeredFramebuffer = gl.GenFramebuffer();
        gl.BindFramebuffer(GLFramebufferTarget.Framebuffer, layeredFramebuffer);
        gl.FramebufferTexture2D(GLFramebufferTarget.Framebuffer, GLFramebufferAttachment.ColorAttachment0, GLTextureTarget.Texture2D, layeredTexture, 0);
        if (gl.CheckFramebufferStatus(GLFramebufferTarget.Framebuffer) != GLEnum.FramebufferComplete)
        {
            Logger.Error("Windows layered overlay framebuffer is not complete.");
            gl.BindFramebuffer(GLFramebufferTarget.Framebuffer, 0);
            CleanupWindowsLayeredBuffers();
            return false;
        }
        gl.BindFramebuffer(GLFramebufferTarget.Framebuffer, 0);

        layeredReadback = new byte[windowWidth * windowHeight * 4];
        return EnsureWindowsLayeredDib();
    }

    private bool EnsureWindowsLayeredDib()
    {
        if (memoryDc == nint.Zero)
            return false;

        BitmapInfo bmi = new()
        {
            Header = new BitmapInfoHeader
            {
                Size = (uint)Marshal.SizeOf<BitmapInfoHeader>(),
                Width = windowWidth,
                Height = -windowHeight,
                Planes = 1,
                BitCount = 32,
                Compression = BiRgb
            }
        };

        dibBitmap = CreateDIBSection(memoryDc, ref bmi, DibRgbColors, out dibBits, nint.Zero, 0);
        if (dibBitmap == nint.Zero || dibBits == nint.Zero)
        {
            Logger.Error($"Failed to create Windows layered overlay DIB. Win32 error: {Marshal.GetLastWin32Error()}");
            return false;
        }

        oldDibBitmap = SelectObject(memoryDc, dibBitmap);
        dibWidth = windowWidth;
        dibHeight = windowHeight;
        return true;
    }

    private unsafe void CopyReadbackToDib()
    {
        if (layeredReadback == null || dibBits == nint.Zero)
            return;

        byte* dst = (byte*)dibBits;
        int stride = windowWidth * 4;

        for (int y = 0; y < windowHeight; y++)
        {
            int srcRow = (windowHeight - y - 1) * stride;
            int dstRow = y * stride;

            for (int x = 0; x < windowWidth; x++)
            {
                int src = srcRow + x * 4;
                int dest = dstRow + x * 4;
                dst[dest] = layeredReadback[src + 2];
                dst[dest + 1] = layeredReadback[src + 1];
                dst[dest + 2] = layeredReadback[src];
                dst[dest + 3] = layeredReadback[src + 3];
            }
        }
    }

    private void CleanupWindowsLayeredOverlay()
    {
        CleanupWindowsLayeredBuffers();

        if (memoryDc != nint.Zero)
        {
            DeleteDC(memoryDc);
            memoryDc = nint.Zero;
        }

        if (screenDc != nint.Zero)
        {
            ReleaseDC(nint.Zero, screenDc);
            screenDc = nint.Zero;
        }

        if (layeredWindow != nint.Zero)
        {
            DestroyWindow(layeredWindow);
            layeredWindow = nint.Zero;
        }
    }

    private void CleanupWindowsLayeredBuffers()
    {
        if (oldDibBitmap != nint.Zero && memoryDc != nint.Zero)
        {
            SelectObject(memoryDc, oldDibBitmap);
            oldDibBitmap = nint.Zero;
        }

        if (dibBitmap != nint.Zero)
        {
            DeleteObject(dibBitmap);
            dibBitmap = nint.Zero;
            dibBits = nint.Zero;
        }

        if (layeredFramebuffer != 0)
        {
            gl.DeleteFramebuffer(layeredFramebuffer);
            layeredFramebuffer = 0;
        }

        if (layeredTexture != 0)
        {
            gl.DeleteTexture(layeredTexture);
            layeredTexture = 0;
        }

        layeredReadback = null;
        dibWidth = 0;
        dibHeight = 0;
    }
#endif

    private void OnUIRender()
    {
        if (isInteracting)
        {
            ImGui.Begin("Interaction Mode", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoBackground);
            ImGui.SetWindowPos(new Vector2(OverlayWidth / 2 - 60, 10), ImGuiCond.Always);
            ImGui.TextColored(new Vector4(0.5f, 0.5f, 0.5f, 1f), "Interaction Mode");

            ImGui.Spacing();
            try
            {
                foreach (var window in windows) {
                    bool isOpen = window.IsWindowOpen;
                    Vector4 color = isOpen ? new Vector4(0.5f, 0.6f, 0.5f, 1f) : new Vector4(0.6f, 0.5f, 0.5f, 1f);

                    ImGui.TextColored(color, isOpen ? "[X]" : "[   ]");
                    ImGui.SameLine();
                    ImGui.TextColored(color, window.Definition.Title);
        
                    if (ImGui.IsItemHovered())
                    {
                        ImGui.SetTooltip("Click to " + (isOpen ? "hide" : "show") + " this window");
                    }
                    if (ImGui.IsItemClicked())
                    {
                        window.IsWindowOpen = !window.IsWindowOpen;
                    }
                }
            } catch (Exception ex)
            {
                Logger.Error($"Error rendering interaction mode window controls: {ex}");
            }
            ImGui.End();
        }

        ImGui.SetNextWindowPos(new Vector2(OverlayWidth - 10, 10), ImGuiCond.Always, new Vector2(1f, 0f));
        ImGui.Begin("Performance Overlay", ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoBackground);
        ImGui.TextColored(new Vector4(1f,1f,1f,0.5f), $"{(int)(1/(AverageFrameTime / 1000f))}");
        ImGui.End();

        foreach (InternalWindow window in windows)
        {
            try
            {
                if (!window.IsWindowOpen) { continue; }
                if (window.Definition.NoWindow.GetValueOrDefault(false))
                {
                    window.Render();
                    continue;
                }

                // Plugin developer has set the width and height, these get applied
                // once each startup. Use ImGuiWindowFlags to disallow movement.
                if (window.Definition.Width.HasValue || window.Definition.Height.HasValue)
                {
                    var width = window.Definition.Width.GetValueOrDefault(480);
                    var height = window.Definition.Height.GetValueOrDefault(320);
                    if (width > 0 && height > 0)
                        ImGui.SetNextWindowSize(new Vector2(width, height), ImGuiCond.Once);
                }

                // Plugin developer has set a sizing function, this is continuous
                // throughout the lifecycle of the window.
                if (window.Definition.SizingFunction.HasValue && window.Definition.SizingFunction.Value != null)
                {
                    var (width, height) = window.Definition.SizingFunction.Value();
                    ImGui.SetNextWindowSize(new Vector2(width, height), ImGuiCond.Always);
                }

                ImGui.SetNextWindowBgAlpha(window.Definition.Alpha.GetValueOrDefault(0.9f));
                ImGui.Begin(window.Definition.Title, window.Definition.Flags.GetValueOrDefault(ImGuiWindowFlags.None));
                
                // Plugin developer has set X and Y values, these are applied
                // once each startup. Use ImGuiWindowFlags to disallow resizing.
                if (window.Definition.X.HasValue || window.Definition.Y.HasValue)
                {
                    int x = (int)window.Definition.X.GetValueOrDefault(OverlayWidth / 2);
                    int y = (int)window.Definition.Y.GetValueOrDefault(OverlayHeight / 2);
                    if (x >= 0 && y >= 0)
                    {
                        ImGui.SetWindowPos(new Vector2(x, y), ImGuiCond.Once);
                    }
                } 
                // If no X and Y are set, then for the first time we'll open this window
                // at the center of the screen.
                else
                {
                    int x = (int)OverlayWidth / 2;
                    int y = (int)OverlayHeight / 2;
                    if (x >= 0 && y >= 0)
                    {
                        ImGui.SetWindowPos(new Vector2(x, y), ImGuiCond.FirstUseEver);
                    }
                }

                // Plugin developer has set a location function, this is continuous
                // throughout the lifecycle of the window.
                if (window.Definition.LocationFunction.HasValue && window.Definition.LocationFunction.Value != null)
                {
                    var (x, y) = window.Definition.LocationFunction.Value();
                    ImGui.SetWindowPos(new Vector2(x, y), ImGuiCond.Always);
                }

                var isCollapsed = ImGui.IsWindowCollapsed();
                if (isCollapsed) {
                    ImGui.End(); 
                    continue; 
                }

                try
                {
                    RenderWindowContextMenu(window);
                } catch (Exception ex)
                {
                    Logger.Error($"Error rendering context menu for window {window.Definition.Title}: {ex}");
                }

                try
                {
                    window.Render();
                } catch (Exception ex)
                {
                    Logger.Error($"Error rendering window {window.Definition.Title}: {ex}");
                }

                ImGui.End();
            }
            catch (Exception ex)
            {
                try { ImGui.End(); }
                catch { }
                Logger.Error($"Error rendering window {window.Definition.Title}: {ex}");
            }
        }
    }

    private unsafe void RenderWindowContextMenu(InternalWindow window)
    {
        if (ImGui.BeginPopupContextWindow((byte*)0, ImGuiPopupFlags.MouseButtonRight))
        {
            window.RenderContextMenu();
            if (ImGui.MenuItem("Close"))
            {
                window.IsWindowOpen = false;
            }
            ImGui.EndPopup();
        }
    }

    private bool InitImGui()
    {
        imGuiContext = ImGui.CreateContext();
        ImGui.SetCurrentContext(imGuiContext);
        
        ImPlot.SetImGuiContext(imGuiContext);
        ImPlotContext = ImPlot.CreateContext();
        ImPlot.SetCurrentContext(ImPlotContext);

        io = ImGui.GetIO();
        io.ConfigFlags |= ImGuiConfigFlags.NavEnableKeyboard;     // Enable Keyboard Controls
        io.ConfigFlags |= ImGuiConfigFlags.NavEnableGamepad;      // Enable Gamepad Controls
        io.ConfigFlags |= ImGuiConfigFlags.DockingEnable;         // Enable Docking
        if (OverlaySettingsHandler.Current.GetSettings().SupportMultipleViewports)
            io.ConfigFlags |= ImGuiConfigFlags.ViewportsEnable;       // Enable Multi-Viewport / Platform Windows

        // Tweak our styling just a little
        ImGui.StyleColorsDark();
        var style = ImGui.GetStyle();
        style.WindowRounding = 3.0f;
        style.Colors[(int)ImGuiCol.TitleBgActive] = new Vector4(0.1f, 0.1f, 0.1f, 1f);

        // And then we scale by the monitor DPI
        var mon = GLFW.GetPrimaryMonitor();
        float mainScale = ImGuiImplGLFW.GetContentScaleForMonitor(Unsafe.BitCast<Hexa.NET.GLFW.GLFWmonitorPtr, Hexa.NET.ImGui.Backends.GLFW.GLFWmonitorPtr>(mon));

        style.ScaleAllSizes(mainScale);
        style.FontScaleDpi = mainScale;
        io.ConfigDpiScaleFonts = true;
        io.ConfigDpiScaleViewports = true;

        List<Tuple<FontStyle, string>> fonts = new List<Tuple<FontStyle, string>>()
        {
            new Tuple<FontStyle, string>(FontStyle.Medium, Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "Fonts", "Geist-Medium.ttf")),
            new Tuple<FontStyle, string>(FontStyle.Regular, Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "Fonts", "Geist-Regular.ttf")),
            new Tuple<FontStyle, string>(FontStyle.SemiBold, Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "Fonts", "Geist-SemiBold.ttf")),
            new Tuple<FontStyle, string>(FontStyle.Bold, Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "Fonts", "Geist-Bold.ttf")),
        };

        // Set fonts
        unsafe
        {
            for (int i = 0; i < fonts.Count; i++)
            {
                string fontPath = fonts[i].Item2;
                if (!File.Exists(fontPath))
                {
                    Logger.Error($"Font file not found at {fontPath}");
                    continue;
                }
                ImFont* font = io.Fonts.AddFontFromFileTTF(fontPath, 18f);
                ImFontPtr fontPtr = new ImFontPtr(font);
                Fonts[fonts[i].Item1] = fontPtr;
            }
        }

        ImGuiImplGLFW.SetCurrentContext(imGuiContext);
        if (!ImGuiImplGLFW.InitForOpenGL(Unsafe.BitCast<GLFWwindowPtr, Hexa.NET.ImGui.Backends.GLFW.GLFWwindowPtr>(glfwWindow), true))
        {
            Logger.Error("Failed to init ImGui Impl GLFW");
            GLFW.Terminate();
            return false;
        }

        ImGuiImplOpenGL3.SetCurrentContext(imGuiContext);
        if (!ImGuiImplOpenGL3.Init(glslVersion))
        {
            Logger.Error("Failed to init ImGui Impl OpenGL3");
            GLFW.Terminate();
            return false;
        }

        gl.Enable(GLEnableCap.Blend);
        gl.BlendFuncSeparate(GLBlendingFactor.SrcAlpha, GLBlendingFactor.OneMinusSrcAlpha, GLBlendingFactor.One, GLBlendingFactor.OneMinusSrcAlpha);
        gl.ClearColor(0f, 0f, 0f, 0f); // Transparent background
#if WINDOWS
        imguiReady = true;
#endif
        return true;
    }

    private bool InitGLFW()
    {
        unsafe
        {
            GLFW.SetErrorCallback((error, description) =>
            {
                # if DEBUG
                Logger.Error($"GLFW Error {error}: {Utils.DecodeStringUTF8(description)}");
                # endif
            });
        }

        unsafe
        {
            Logger.Info("Initializing GLFW Version: " + Utils.DecodeStringUTF8(GLFW.GetVersionString()));
        }

        // This code sets the platform to X11 instead of wayland. This only needs to be
        // done inside vscode for whatever reason. https://github.com/opentk/opentk/issues/1823
        string? sessionType = Environment.GetEnvironmentVariable("XDG_SESSION_TYPE");
        string? useWayland = Environment.GetEnvironmentVariable("GLFW_USE_WAYLAND");
        if (sessionType == "wayland" && useWayland == "0")
        {
            GLFW.InitHint(GLFW.GLFW_PLATFORM, GLFW.GLFW_PLATFORM_X11);
        }

        Console.WriteLine("Initializing GLFW...");
        GLFW.Init();
        GLFW.WindowHint(GLFW.GLFW_CONTEXT_VERSION_MAJOR, 3);
        GLFW.WindowHint(GLFW.GLFW_CONTEXT_VERSION_MINOR, 2);
#if !WINDOWS
        GLFW.WindowHint(GLFW.GLFW_OPENGL_PROFILE, GLFW.GLFW_OPENGL_CORE_PROFILE);  // 3.2+ only
#endif

        GLFW.WindowHint(GLFW.GLFW_TRANSPARENT_FRAMEBUFFER, 1);  // Transparent
        GLFW.WindowHint(GLFW.GLFW_ALPHA_BITS, 8);
        GLFW.WindowHint(GLFW.GLFW_DECORATED, 0);                // No window decorations
        GLFW.WindowHint(GLFW.GLFW_FLOATING, 1);                 // Always on top
        GLFW.WindowHint(GLFW.GLFW_FOCUSED, 0);                  // Start unfocused
        GLFW.WindowHint(GLFW.GLFW_FOCUS_ON_SHOW, 0);            // Start unfocused
        
        var mon = GLFW.GetPrimaryMonitor();
        int width, height;
        width = GLFW.GetVideoMode(mon).Width;
        height = GLFW.GetVideoMode(mon).Height;

        // NOTE: Width and height set to screen-2
        // If they are set to the screen size, windows does some optimizations that cause the window
        // to go full black when focused. Setting these to -2 seems to prevent that.
        windowWidth = width - 2;
        windowHeight = height - 2;
        glfwWindow = GLFW.CreateWindow(windowWidth, windowHeight, "ETS2LA overlay", null, null);
        if (glfwWindow.IsNull)
        {
            Logger.Error("Failed to create GLFW window");
            GLFW.Terminate();
            return false;
        }

        # if WINDOWS
        GLFW.HideWindow(glfwWindow);
        # endif

        return true;
    }

    public void RegisterWindow(WindowDefinition def, Action renderAction, Optional<Action> renderContextMenuAction = default)
    {
        foreach (var window in windows)
        {
            if (window.Definition.Title == def.Title)
            {
                window.Definition = def;
                window.Render = renderAction;
                window.RenderContextMenu = renderContextMenuAction.GetValueOrDefault(() => { });
                return;
            }
        }
        
        var newWindow = new ExternalWindow(def, renderAction, renderContextMenuAction.GetValueOrDefault(() => { }));
        windows.Add(newWindow);
    }

    public void UnregisterWindow(WindowDefinition def)
    {
        windows.RemoveAll(w => w.Definition.Title == def.Title);
    }

    public void OpenWindow(string windowName)
    {
        var window = windows.FirstOrDefault(w => w.Definition.Title == windowName);
        if (window != null)
        {
            window.IsWindowOpen = true;
        }
    }

    public void CloseWindow(string windowName)
    {
        var window = windows.FirstOrDefault(w => w.Definition.Title == windowName);
        if (window != null)
        {
            window.IsWindowOpen = false;
        }
    }

    public void Shutdown()
    {
        shutdown = true;
    }
}
