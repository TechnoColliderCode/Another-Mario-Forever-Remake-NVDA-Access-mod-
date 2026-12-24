using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace AmfrAccess;

/// <summary>
/// Registers F1..F10 as global hotkeys and queues the pressed key codes.
/// </summary>
internal sealed class HotKeys : IDisposable
{
    private const int WM_HOTKEY = 0x0312;
    private const uint WM_QUIT = 0x0012;
    private const uint VK_F1 = 0x70;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    [DllImport("user32.dll")]
    private static extern bool GetMessage(out MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

    [DllImport("user32.dll")]
    private static extern bool TranslateMessage(ref MSG lpMsg);

    [DllImport("user32.dll")]
    private static extern IntPtr DispatchMessage(ref MSG lpMsg);

    [DllImport("user32.dll")]
    private static extern bool PostThreadMessage(uint idThread, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG
    {
        public IntPtr hwnd;
        public uint message;
        public IntPtr wParam;
        public IntPtr lParam;
        public uint time;
        public int ptX;
        public int ptY;
    }

    public readonly ConcurrentQueue<int> Pressed = new();

    private readonly int[] _ids = new int[10];
    private Thread? _thread;
    private uint _threadId;
    private readonly ManualResetEventSlim _ready = new(false);

    public void Start()
    {
        _thread = new Thread(ThreadMain) { IsBackground = true, Name = "AmfrAccessHotKeys" };
        _thread.Start();
        _ready.Wait(2000);
    }

    private void ThreadMain()
    {
        _threadId = GetCurrentThreadId();
        for (int i = 0; i < 10; i++)
        {
            int id = i + 1;
            _ids[i] = id;
            if (!RegisterHotKey(IntPtr.Zero, id, 0, VK_F1 + (uint)i))
            {
                Console.WriteLine($"Warning: could not register F{i + 1} hotkey (it may be used by another program).");
            }
        }
        _ready.Set();

        while (GetMessage(out MSG msg, IntPtr.Zero, 0, 0))
        {
            if (msg.message == WM_HOTKEY)
                Pressed.Enqueue((int)msg.wParam);
            else
            {
                TranslateMessage(ref msg);
                DispatchMessage(ref msg);
            }
        }
    }

    public void Dispose()
    {
        if (_threadId != 0)
            PostThreadMessage(_threadId, WM_QUIT, IntPtr.Zero, IntPtr.Zero);
        for (int i = 0; i < _ids.Length; i++)
        {
            if (_ids[i] != 0)
                UnregisterHotKey(IntPtr.Zero, _ids[i]);
        }
    }
}
