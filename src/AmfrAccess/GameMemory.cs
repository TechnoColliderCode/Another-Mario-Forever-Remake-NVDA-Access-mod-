using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace AmfrAccess;

internal sealed class GameObject
{
    public int Number;
    public int Handle;
    public string Name = "";
    public int Type;
    public int X;
    public int Y;
    public int W;
    public int H;
    public string Identifier = "";
    public bool Destroyed;
    public bool Visible = true;
    public bool IsSystem;
    public int ValueType;
    public int RawInt;
    public int IntValue;
    public double DoubleValue;
    public string StringValue = "";
    public string Text = "";
}

internal sealed class GameSnapshot
{
    public int FrameIndex;
    public int FrameCount;
    public int Fps;
    public int Build;
    public int LevelWidth;
    public int LevelHeight;
    public List<GameObject> Objects = new();
}

/// <summary>
/// Reads the Clickteam Fusion 2.5 runtime state of Another Mario Forever Remake.
/// The layout follows the public CTFPV project (runtime version 770, build 292+).
/// </summary>
internal sealed class GameMemory : IDisposable
{
    private const uint PROCESS_VM_READ = 0x0010;
    private const uint PROCESS_QUERY_INFORMATION = 0x0400;
    private const uint MEM_COMMIT = 0x1000;
    private const uint PAGE_GUARD = 0x100;
    private const uint PAGE_NOACCESS = 0x01;
    private const int MaxObjectsCap = 4096;
    private const int OddOffset = 0x2A8; // 680, used by build 292 and newer

    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORY_BASIC_INFORMATION
    {
        public IntPtr BaseAddress;
        public IntPtr AllocationBase;
        public uint AllocationProtect;
        public IntPtr RegionSize;
        public uint State;
        public uint Protect;
        public uint Type;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool ReadProcessMemory(IntPtr hProcess, IntPtr baseAddress, byte[] buffer, int size, out IntPtr bytesRead);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr VirtualQueryEx(IntPtr hProcess, IntPtr address, out MEMORY_BASIC_INFORMATION mbi, IntPtr length);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);

    private IntPtr _h;
    private int _pid;
    private long _base;
    private long _mainPointer;
    private int _frameCount;
    private int _fps;
    private int _build;

    private readonly byte[] _tmp4 = new byte[4];
    private readonly byte[] _objBuf = new byte[0x100];
    private readonly byte[] _sysBuf = new byte[0x300];
    private readonly byte[] _strBuf = new byte[1024];

    public bool IsAttached => _h != IntPtr.Zero && _mainPointer > 0;
    public int ProcessId => _pid;
    public int FrameCount => _frameCount;
    public int Fps => _fps;
    public int Build => _build;

    public bool Attach()
    {
        Detach();

        Process[] procs;
        try
        {
            procs = Process.GetProcessesByName("Another Mario Forever Remake");
        }
        catch
        {
            return false;
        }

        if (procs.Length == 0)
            return false;

        Process proc = procs[0];
        try
        {
            _pid = proc.Id;
            _base = proc.MainModule!.BaseAddress.ToInt64();
        }
        catch
        {
            return false;
        }

        _h = OpenProcess(PROCESS_VM_READ | PROCESS_QUERY_INFORMATION, false, _pid);
        if (_h == IntPtr.Zero)
            return false;

        long header = FindHeader();
        if (header == 0)
        {
            Detach();
            return false;
        }

        _mainPointer = FindMainPointer(header);
        if (_mainPointer <= 0)
        {
            Detach();
            return false;
        }

        _frameCount = ReadInt(_base + _mainPointer + 0xC4);
        _fps = ReadInt(_base + _mainPointer + 0x78);
        _build = ReadInt(_base + _mainPointer + 0xC);
        if (_frameCount <= 0 || _frameCount > 1000)
        {
            Detach();
            return false;
        }

        return true;
    }

    public void Detach()
    {
        if (_h != IntPtr.Zero)
        {
            CloseHandle(_h);
            _h = IntPtr.Zero;
        }
        _mainPointer = 0;
        _frameCount = 0;
        _fps = 0;
        _build = 0;
    }

    public void Dispose() => Detach();

    public GameSnapshot? Poll()
    {
        if (_h == IntPtr.Zero || _mainPointer <= 0)
            return null;

        int frame = ReadInt(_base + _mainPointer + 0x1F0);
        if (frame < 0 || frame >= _frameCount)
            return null;

        long framePtr = ReadInt(_base + _mainPointer + 4);
        if (framePtr == 0)
            return null;

        int maxObjects = ReadU16(framePtr + 0x8F0);
        if (maxObjects <= 0)
            return null;
        if (maxObjects > MaxObjectsCap)
            maxObjects = MaxObjectsCap;

        var snap = new GameSnapshot
        {
            FrameIndex = frame,
            FrameCount = _frameCount,
            Fps = _fps,
            Build = _build,
            LevelWidth = ReadInt(framePtr + 0x24),
            LevelHeight = ReadInt(framePtr + 0x28),
        };
        if (snap.LevelWidth <= 0)
            snap.LevelWidth = ReadInt(framePtr + 0x0);
        if (snap.LevelHeight <= 0)
            snap.LevelHeight = ReadInt(framePtr + 0x4);

        for (int i = 0; i < maxObjects; i++)
        {
            int ptr = ReadInt(framePtr + 0x8D0 + i * 8);
            if (ptr == 0)
                continue;
            if (!ReadInto(ptr, _objBuf, _objBuf.Length))
                continue;

            var o = new GameObject
            {
                Number = BinaryPrimitives.ReadInt16LittleEndian(_objBuf.AsSpan(0x0, 2)),
                Handle = BinaryPrimitives.ReadUInt16LittleEndian(_objBuf.AsSpan(0x12, 2)),
                Type = BinaryPrimitives.ReadUInt16LittleEndian(_objBuf.AsSpan(0x18, 2)),
                X = BinaryPrimitives.ReadInt32LittleEndian(_objBuf.AsSpan(0x4C, 4)),
                Y = BinaryPrimitives.ReadInt32LittleEndian(_objBuf.AsSpan(0x54, 4)),
                W = BinaryPrimitives.ReadInt32LittleEndian(_objBuf.AsSpan(0x60, 4)),
                H = BinaryPrimitives.ReadInt32LittleEndian(_objBuf.AsSpan(0x64, 4)),
                Identifier = Encoding.ASCII.GetString(_objBuf, 0xB4, 4).TrimEnd('\0'),
            };
            ushort flags = BinaryPrimitives.ReadUInt16LittleEndian(_objBuf.AsSpan(0x7C, 2));
            o.Destroyed = (flags & 1) != 0;
            o.Name = GameData.ObjectNames.TryGetValue(o.Handle, out string? nm) ? nm : "Object " + o.Handle;
            o.IsSystem = IsSystemIdentifier(o.Identifier);

            if (o.IsSystem)
            {
                if (!ReadInto(ptr, _sysBuf, _sysBuf.Length))
                    continue;

                ushort sflags = BinaryPrimitives.ReadUInt16LittleEndian(_sysBuf.AsSpan(0x1EE, 2));
                o.Visible = (sflags & 0x20) != 0 && (sflags & 1) == 0;

                o.ValueType = (int)BinaryPrimitives.ReadUInt32LittleEndian(_sysBuf.AsSpan(OddOffset + 8, 4));
                if (o.ValueType == 0)
                {
                    o.RawInt = BinaryPrimitives.ReadInt32LittleEndian(_sysBuf.AsSpan(OddOffset + 16, 4));
                    // Fusion stores counter values inverted (value = -raw - 1).
                    o.IntValue = o.RawInt < 0 ? -o.RawInt - 1 : o.RawInt;
                }
                else if (o.ValueType == 2)
                {
                    o.DoubleValue = BinaryPrimitives.ReadDoubleLittleEndian(_sysBuf.AsSpan(OddOffset + 16, 8));
                }
                else if (o.ValueType == 1)
                {
                    int sptr = BinaryPrimitives.ReadInt32LittleEndian(_sysBuf.AsSpan(OddOffset + 16, 4));
                    o.StringValue = ReadUnicode(sptr);
                }

                int tptr = BinaryPrimitives.ReadInt32LittleEndian(_sysBuf.AsSpan(OddOffset + 52, 4));
                o.Text = ReadUnicode(tptr);
            }

            snap.Objects.Add(o);
        }

        return snap;
    }

    private static bool IsSystemIdentifier(string id)
    {
        return id is "CNTR" or "LIVE" or "TEXT" or "XT??" or "TR??" or "TE" or "CN";
    }

    private long FindHeader()
    {
        long addr = 0;
        const long maxAddr = 0x7FFFFFFF;
        int mbiSize = Marshal.SizeOf<MEMORY_BASIC_INFORMATION>();
        byte[] chunk = new byte[1 << 20];

        while (addr < maxAddr)
        {
            if (VirtualQueryEx(_h, (IntPtr)addr, out MEMORY_BASIC_INFORMATION mbi, (IntPtr)mbiSize) == IntPtr.Zero)
                break;

            long regionBase = mbi.BaseAddress.ToInt64();
            long regionSize = mbi.RegionSize.ToInt64();
            if (regionSize <= 0)
                break;

            bool readable = mbi.State == MEM_COMMIT && (mbi.Protect & (PAGE_NOACCESS | PAGE_GUARD)) == 0;
            if (readable)
            {
                long pos = regionBase;
                long end = regionBase + regionSize;
                while (pos < end)
                {
                    int toRead = (int)Math.Min(chunk.Length, end - pos);
                    if (toRead < 8)
                        break;

                    if (ReadProcessMemory(_h, (IntPtr)pos, chunk, toRead, out IntPtr read))
                    {
                        int n = read.ToInt32();
                        for (int i = 0; i + 8 <= n; i++)
                        {
                            if (chunk[i] == (byte)'P' && chunk[i + 1] == (byte)'A' && chunk[i + 2] == (byte)'M' &&
                                (chunk[i + 3] == (byte)'U' || chunk[i + 3] == (byte)'E'))
                            {
                                ushort ver = BinaryPrimitives.ReadUInt16LittleEndian(chunk.AsSpan(i + 4, 2));
                                if (ver == 770)
                                    return pos + i;
                            }
                        }
                    }

                    if (toRead <= 8)
                        break;
                    pos += toRead - 8;
                }
            }

            long next = regionBase + regionSize;
            if (next <= addr)
                break;
            addr = next;
        }

        return 0;
    }

    private long FindMainPointer(long headerAddr)
    {
        const int scanSize = 0x100000;
        byte[] buf = new byte[scanSize];
        if (!ReadInto(_base, buf, scanSize))
            return 0;

        byte[] magic = new byte[4];
        if (!ReadInto(headerAddr, magic, 4))
            return 0;

        int target = (int)headerAddr;
        for (int off = 0; off + 4 <= scanSize; off += 4)
        {
            if (BinaryPrimitives.ReadInt32LittleEndian(buf.AsSpan(off, 4)) != target)
                continue;

            byte[] check = new byte[4];
            if (ReadInto(_base + off, check, 4) &&
                check[0] == magic[0] && check[1] == magic[1] && check[2] == magic[2] && check[3] == magic[3])
            {
                return off;
            }
        }

        return 0;
    }

    private bool ReadInto(long addr, byte[] buf, int size)
    {
        if (addr <= 0 || addr > 0xFFFFFFFFL)
            return false;
        return ReadProcessMemory(_h, (IntPtr)addr, buf, size, out IntPtr read) && read.ToInt64() == size;
    }

    private int ReadInt(long addr)
    {
        if (!ReadInto(addr, _tmp4, 4))
            return 0;
        return BinaryPrimitives.ReadInt32LittleEndian(_tmp4);
    }

    private ushort ReadU16(long addr)
    {
        if (!ReadInto(addr, _tmp4, 2))
            return 0;
        return BinaryPrimitives.ReadUInt16LittleEndian(_tmp4);
    }

    private string ReadUnicode(long ptr)
    {
        if (ptr <= 0 || ptr > 0xFFFFFFFFL)
            return "";
        if (!ReadInto(ptr, _strBuf, _strBuf.Length))
            return "";

        int len = 0;
        while (len + 1 < _strBuf.Length)
        {
            if (_strBuf[len] == 0 && _strBuf[len + 1] == 0)
                break;
            len += 2;
        }
        return Encoding.Unicode.GetString(_strBuf, 0, len);
    }
}
