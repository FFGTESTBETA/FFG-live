using System;
using System.Runtime.InteropServices;
using System.IO;
using System.Text;
using Windows.Graphics.DirectX.Direct3D11;
using System.Runtime.InteropServices.WindowsRuntime;
using P = System.IntPtr;
[ComImport,Guid("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface ItemFactory
{
    [PreserveSig] int CreateForWindow(P hwnd, ref Guid iid, out P item);
}
[ComImport,Guid("A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
interface Access
{
    [PreserveSig] int GetInterface(ref Guid id, out P p);
}

// Thin x64 bindings to the Windows D3D11 and DXGI COM interfaces.
// Every native pointer held by this class owns one reference. The render
// thread owns the immediate context and is also responsible for disposal.
sealed partial class GraphicsEngine : IDisposable
{
    // Layouts use DXGI and D3D11 field order. The build always targets x64.
    [StructLayout(LayoutKind.Sequential)]
    struct Swap { public uint w, h, num, den, fmt, scan, scale, samples, quality, use, buffers; public P window; public uint windowed, effect, flags; }
    [StructLayout(LayoutKind.Sequential)]
    struct Tex { public uint w, h, mips, array, fmt, samples, quality, usage, bind, cpu, flags; }
    [StructLayout(LayoutKind.Sequential)]
    struct View { public float x, y, w, h, min, max; }
    [DllImport("d3d11.dll")]
    static extern int D3D11CreateDeviceAndSwapChain(P adapter, int type, P soft, uint flags, P levels, int count, int sdk, ref Swap desc, out P chain, out P device, out int level, out P ctx);
    [DllImport("d3d11.dll")]
    static extern int CreateDirect3D11DeviceFromDXGIDevice(P dxgi, out P obj);
    [DllImport("d3dcompiler_47.dll")]
    static extern int D3DCompile(byte[] code, P len, string name, P defs, P inc, string entry, string target, uint flags, uint f, out P blob, out P error);
    delegate int GetBuffer(P s, uint i, ref Guid id, out P obj);
    delegate int Present(P s, int sync, int flags);
    delegate int CreateTex(P d, ref Tex info, P initial, out P tex);
    delegate int MakeView(P d, P resource, P desc, out P view);
    delegate int MakeShader(P d, P data, P len, P link, out P shader);
    delegate P Blob(P b);
    delegate void SetShader(P ctx, P shader, P classes, int n);
    delegate void SetRes(P ctx, int start, int n, [In] P[] res);
    delegate void SetRT(P ctx, int n, ref P rt, P depth);
    delegate void SetVP(P ctx, int n, ref View v);
    delegate void Copy(P ctx, P dst, P src);
    delegate void Top(P ctx, int type);
    delegate void Draw(P ctx, int count, int first);
    delegate void Upload(P ctx, P resource, int index, P box, [In] byte[] bytes, int row, int total);
    
    [StructLayout(LayoutKind.Sequential)]
    struct Desc { public uint size, usage, bind, cpu, flags, stride; }
    delegate int MakeCB(P dev, ref Desc d, P init, out P cb);

    // Vtable offsets include IUnknown. Cache delegates by entry address
    // for the lifetime of this device, including during overlay restarts.
    readonly System.Collections.Generic.Dictionary<P, Delegate> methods =
        new System.Collections.Generic.Dictionary<P, Delegate>();

    T Fn<T>(P instance, int slot) where T : class
    {
        if (instance == P.Zero) throw new ObjectDisposedException("D3D11");
        P address = Marshal.ReadIntPtr(Marshal.ReadIntPtr(instance), slot * P.Size);
        Delegate fn;
        if (!methods.TryGetValue(address, out fn) || !(fn is T))
        {
            fn = Marshal.GetDelegateForFunctionPointer(address, typeof(T));
            methods[address] = fn;
        }
        return (T)(object)fn;
    }

    static void Check(int hr) { Marshal.ThrowExceptionForHR(hr); }

    static void Release(ref P ptr)
    {
        if (ptr != P.Zero) Marshal.Release(ptr);
        ptr = P.Zero;
    }

    static readonly Guid TextureId = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c");
    P dev, ctx, swap, rt, vs, psFlow, output, cb;
    P field, fieldRT, fieldSR, a, b, sa, sb;
    int w, h, tile, cols, rows;
    string code;
    readonly P[] resources = new P[3], empty = new P[3];
    readonly byte[] settings = new byte[16];
    public IDirect3DDevice Gpu { get; private set; }
    public bool Hdr, Compare;
    public int Brightness = 100;
    public int Profile = 1;

    P Shader(string entry)
    {
        bool vert = entry == "vertex";
        byte[] data = Encoding.ASCII.GetBytes(code);
        P blob, errors, result;
        int hr = D3DCompile(data, (P)data.Length, "Interpolation.hlsl", P.Zero, P.Zero,
                            entry, vert ? "vs_5_0" : "ps_5_0", 0, 0, out blob, out errors);
        try
        {
            if (hr < 0 && errors != P.Zero)
                throw new Exception(Marshal.PtrToStringAnsi(Fn<Blob>(errors, 3)(errors)));
            Check(hr);
            Check(Fn<MakeShader>(dev, vert ? 12 : 15)(dev, Fn<Blob>(blob, 3)(blob),
                  Fn<Blob>(blob, 4)(blob), P.Zero, out result));
            return result;
        }
        finally { Release(ref blob); Release(ref errors); }
    }

    void Texture(bool flow, out P texture, out P srv)
    {
        var desc = new Tex {
            w = (uint)(flow ? cols : w), h = (uint)(flow ? rows : h), mips = 1, array = 1,
            fmt = flow || Hdr ? 10u : 87u, samples = 1, bind = flow ? 40u : 8u
        };
        Check(Fn<CreateTex>(dev, 5)(dev, ref desc, P.Zero, out texture));
        Check(Fn<MakeView>(dev, 7)(dev, texture, P.Zero, out srv));
    }

    public void Init(P hwnd, int width, int height)
    {
        w = width;
        h = height;
        tile = Profile == 0 ? 16 : 8;
        cols = (w + tile - 1) / tile;
        rows = (h + tile - 1) / tile;
        var desc = new Swap {
            w = (uint)w, h = (uint)h, den = 1, fmt = Hdr ? 10u : 87u,
            effect = Hdr ? 3u : 0u, samples = 1, use = 32, buffers = 2,
            window = hwnd, windowed = 1
        };
        int level;
        Check(D3D11CreateDeviceAndSwapChain(P.Zero, 1, P.Zero, 32, P.Zero, 0, 7,
              ref desc, out swap, out dev, out level, out ctx));
        if (level < 0xb000) throw new NotSupportedException("D3D feature level 11_0 required.");

        Guid dxgiId = new Guid("54ec77fa-1377-44e6-8c32-88fd5f44c84c");
        P dxgi, wrapper;
        Check(Marshal.QueryInterface(dev, ref dxgiId, out dxgi));
        try
        {
            Check(CreateDirect3D11DeviceFromDXGIDevice(dxgi, out wrapper));
            try { Gpu = (IDirect3DDevice)Marshal.GetObjectForIUnknown(wrapper); }
            finally { Release(ref wrapper); }
        }
        finally { Release(ref dxgi); }

        P back;
        Guid id = TextureId;
        Check(Fn<GetBuffer>(swap, 9)(swap, 0, ref id, out back));
        try { Check(Fn<MakeView>(dev, 9)(dev, back, P.Zero, out rt)); }
        finally { Release(ref back); }

        Texture(false, out a, out sa);
        Texture(false, out b, out sb);
        Texture(true, out field, out fieldSR);
        Check(Fn<MakeView>(dev, 9)(dev, field, P.Zero, out fieldRT));

        using (var stream = typeof(GraphicsEngine).Assembly.GetManifestResourceStream("Interpolation.hlsl"))
        using (var reader = new StreamReader(stream))
        {
            code = "#define W " + w + "\n#define H " + h + "\n#define TILE " + tile +
                   "\n#define FAST " + (Profile == 0 ? 1 : 0) +
                   "\n#define DETAIL " + (Profile == 2 ? 1 : 0) + "\n" + reader.ReadToEnd();
        }
        vs = Shader("vertex");
        psFlow = Shader("flow");
        output = Shader("outputFrame");
        var constants = new Desc { size = 16, bind = 4 };
        Check(Fn<MakeCB>(dev, 3)(dev, ref constants, P.Zero, out cb));
        Fn<SetRes>(ctx, 16)(ctx, 0, 1, new P[] { cb }); // PSSetConstantBuffers
        Fn<Top>(ctx, 24)(ctx, 4); // triangle list
        Fn<SetShader>(ctx, 11)(ctx, vs, P.Zero, 0);
    }

    void Pass(P target, P shader, bool small)
    {
        var v = new View { w = small ? cols : w, h = small ? rows : h, max = 1 };
        Fn<SetVP>(ctx, 44)(ctx, 1, ref v);
        Fn<SetRT>(ctx, 33)(ctx, 1, ref target, P.Zero);
        resources[0] = sa;
        resources[1] = sb;
        resources[2] = small ? P.Zero : fieldSR;
        Fn<SetRes>(ctx, 8)(ctx, 0, 3, resources);
        Fn<SetShader>(ctx, 9)(ctx, shader, P.Zero, 0);
        Fn<Draw>(ctx, 13)(ctx, 3, 0);
        Fn<SetRes>(ctx, 8)(ctx, 0, 3, empty);
    }

    void Rotate()
    {
        P temp = a; a = b; b = temp;
        temp = sa; sa = sb; sb = temp;
    }

    public void Input(IDirect3DSurface frame, bool reset)
    {
        var size = frame.Description;
        if (size.Width != w || size.Height != h || (int)size.Format != (Hdr ? 10 : 87))
            throw new InvalidOperationException("Capture format changed.");
        Rotate();
        Guid id = TextureId;
        P src;
        Check(((Access)(object)frame).GetInterface(ref id, out src));
        try
        {
            Fn<Copy>(ctx, 47)(ctx, b, src);
            if (reset) Fn<Copy>(ctx, 47)(ctx, a, src);
        }
        finally { Release(ref src); }
        Pass(fieldRT, psFlow, true);
    }

    // Only the synthetic demo and tests upload pixels from the CPU.
    public void Synthetic(byte[] data, bool reset)
    {
        if (Hdr || data.Length != w * h * 4) throw new ArgumentException("Expected SDR BGRA.");
        Rotate();
        Fn<Upload>(ctx, 48)(ctx, b, 0, P.Zero, data, w * 4, 0);
        if (reset) Fn<Copy>(ctx, 47)(ctx, a, b);
        Pass(fieldRT, psFlow, true);
    }

    void Render(float phase)
    {
        Buffer.BlockCopy(BitConverter.GetBytes(phase), 0, settings, 0, 4);
        Buffer.BlockCopy(BitConverter.GetBytes(Brightness * .01f), 0, settings, 4, 4);
        Buffer.BlockCopy(BitConverter.GetBytes(Compare ? 1f : 0f), 0, settings, 8, 4);
        Fn<Upload>(ctx, 48)(ctx, cb, 0, P.Zero, settings, 0, 0);
        Pass(rt, output, false);
    }

    public bool PresentFrame(float phase)
    {
        Render(phase);
        int hr = Fn<Present>(swap, 8)(swap, 0, 0);
        Check(hr);
        return hr == 0;
    }

    public void Dispose()
    {
        try { if (Gpu != null) Gpu.Dispose(); }
        finally
        {
            Gpu = null;
            Release(ref cb); Release(ref output); Release(ref vs); Release(ref psFlow);
            Release(ref fieldSR); Release(ref fieldRT); Release(ref field);
            Release(ref sa); Release(ref sb); Release(ref a); Release(ref b);
            Release(ref rt); Release(ref swap); Release(ref ctx); Release(ref dev);
            methods.Clear();
        }
    }
}

