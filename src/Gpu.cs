using System.Numerics;
using System.Runtime.InteropServices;
using SharpGen.Runtime;
using Vortice;
using Vortice.D3DCompiler;
using Vortice.Direct2D1;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DirectComposition;
using Vortice.DirectWrite;
using Vortice.DXGI;
using FeatureLevel = Vortice.Direct3D.FeatureLevel;
using Filter = Vortice.Direct3D11.Filter;
using Blend = Vortice.Direct3D11.Blend;
using BlendDescription = Vortice.Direct3D11.BlendDescription;

namespace Flipside;

/// <summary>One glass shape (or window card). Layout must match the shader's cbuffer.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct GlassCB
{
    public Vector4 Rect;   // x, y, w, h in surface pixels
    public Vector4 Surf;   // surface w, h, and its position on the monitor
    public Vector4 Desk;   // backdrop w, h, corner radius, corner exponent
    public Vector4 Tint;   // rgb + amount
    public Vector4 P0;     // blur, bevel width, bend strength, rim light
    public Vector4 P1;     // alpha, shadow alpha, shadow size, saturation
    public Vector4 P2;     // auto-darken, colour fringe, rotation, lift
    public Vector4 Fill;   // solid colour laid over the glass
    public Vector4 Tail;   // tail x offset, tail size, outline width, card title height
}

public static class Gpu
{
    public static readonly object Lock = new();
    public static ID3D11Device Dev; public static ID3D11DeviceContext Ctx; public static IDXGIDevice Dxgi; public static IDXGIFactory2 Factory;
    public static ID2D1Factory1 D2F; public static ID2D1Device D2D; public static ID2D1DeviceContext Dc;
    public static IDWriteFactory DW; public static IDCompositionDevice Comp;
    /// <summary>Every screen, the main one first.</summary>
    public static readonly List<Display> Displays = new(); public static Display Main; public static ID3D11Texture2D Desk => Main.Desk;
    public static RECT Mon => Main.Mon; public static float Scale => Main.Scale;
    public static Display At(int x, int y) => Displays.Find(d => x >= d.Mon.L && x < d.Mon.R && y >= d.Mon.T && y < d.Mon.B) ?? Main;
    static ID3D11VertexShader vs; internal static ID3D11VertexShader vsFull; internal static ID3D11PixelShader psHalf; static ID3D11PixelShader psGlass, psCard; static ID3D11Buffer cb;
    internal static ID3D11SamplerState samp; static ID3D11BlendState blend;

    /// <summary>The programs needed straight away are built on other threads while the graphics card is being set up, which takes about as long.</summary>
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Task<byte[]>> early = new();
    static void Early(string entry, string profile, string extra = "") => early[entry] = Task.Run(() => Build(entry, profile, extra));
    public static byte[] Shader(string entry, string profile, string extra = "") => early.TryRemove(entry, out var t) ? t.GetAwaiter().GetResult() : Build(entry, profile, extra);

    public static void Init()
    {
        Early("glass", "ps_5_0"); Early("card", "ps_5_0"); Early("vs", "vs_5_0"); Early("full", "vs_5_0"); Early("half_", "ps_5_0"); if (!Film.On) Early("win", "ps_5_0", WinAnim.Code);
        using (var f = DXGI.CreateDXGIFactory1<IDXGIFactory1>())
        {
            IDXGIAdapter1 pick = null; var all = new List<(IDXGIAdapter1 ad, Display d)>();
            for (uint a = 0; f.EnumAdapters1(a, out var ad).Success; a++)
                for (uint o = 0; ad.EnumOutputs(o, out var op).Success; o++)
                {
                    var q = op.Description; var c = q.DesktopCoordinates; if (!q.AttachedToDesktop || c.Right <= c.Left || all.Any(x => x.d.Name == q.DeviceName)) { op.Dispose(); continue; }
                    var d = new Display { Name = q.DeviceName, Mon = new RECT(c.Left, c.Top, c.Right, c.Bottom), Main = pick == null && c.Left == 0 && c.Top == 0, Output = op }; if (d.Main) { pick = ad; Main = d; } all.Add((ad, d));
                }
            if (Main == null && all.Count > 0) { pick = all[0].ad; Main = all[0].d; Main.Main = true; }
            foreach (var (ad, d) in all.OrderByDescending(x => x.d.Main).ThenBy(x => x.d.Mon.L)) { d.Blind = ad != pick; d.Scale = Display.ScaleOf(d.Mon); if (d.Main || !Film.On) Displays.Add(d); }
            D3D11.D3D11CreateDevice(pick, DriverType.Unknown, DeviceCreationFlags.BgraSupport, new[] { FeatureLevel.Level_11_0 }, out Dev, out Ctx).CheckError();
        }
        if (Film.On) Main.Mon = new RECT(0, 0, Film.SW, Film.SH);
        using (var mt = Ctx.QueryInterface<ID3D11Multithread>()) mt.SetMultithreadProtected(true);
        Dxgi = Dev.QueryInterface<IDXGIDevice>();
        using (var ad = Dxgi.GetAdapter()) Factory = ad.GetParent<IDXGIFactory2>();
        D2F = D2D1.D2D1CreateFactory<ID2D1Factory1>(Vortice.Direct2D1.FactoryType.MultiThreaded);
        D2D = D2F.CreateDevice(Dxgi);
        Dc = D2D.CreateDeviceContext(DeviceContextOptions.None);
        DW = DWrite.DWriteCreateFactory<IDWriteFactory>();
        Comp = DComp.DCompositionCreateDevice<IDCompositionDevice>(Dxgi);

        vs = Dev.CreateVertexShader(Shader("vs", "vs_5_0"));
        vsFull = Dev.CreateVertexShader(Shader("full", "vs_5_0"));
        psGlass = Dev.CreatePixelShader(Shader("glass", "ps_5_0"));
        psCard = Dev.CreatePixelShader(Shader("card", "ps_5_0"));
        cb = Dev.CreateBuffer((uint)Marshal.SizeOf<GlassCB>(), BindFlags.ConstantBuffer);
        samp = Dev.CreateSamplerState(new SamplerDescription { Filter = Filter.MinMagMipLinear, AddressU = TextureAddressMode.Mirror, AddressV = TextureAddressMode.Mirror, AddressW = TextureAddressMode.Clamp, MaxLOD = float.MaxValue, MaxAnisotropy = 1 });
        blend = Dev.CreateBlendState(new BlendDescription(Blend.One, Blend.InverseSourceAlpha, Blend.One, Blend.InverseSourceAlpha));

        psHalf = Dev.CreatePixelShader(Shader("half_", "ps_5_0")); Main.Create();
    }

    static byte[] Build(string entry, string profile, string extra)
    {
        var r = Compiler.Compile(Hlsl + extra, entry, "glass.hlsl", profile, out Blob code, out Blob err);
        if (r.Failure) throw new Exception("shader " + entry + ": " + err?.AsString());
        return code.AsBytes();
    }

    public static unsafe void Shape(ID3D11RenderTargetView rtv, int w, int h, in GlassCB c, ID3D11ShaderResourceView tex, ID3D11PixelShader own = null, ID3D11ShaderResourceView desk = null)
    {
        Ctx.OMSetRenderTargets(rtv);
        Ctx.RSSetViewport(0, 0, w, h);
        Ctx.IASetPrimitiveTopology(PrimitiveTopology.TriangleStrip);
        Ctx.IASetInputLayout(null);
        fixed (GlassCB* p = &c) Ctx.UpdateSubresource(cb, 0, null, (IntPtr)p, 0, 0);
        Ctx.VSSetShader(vs); Ctx.PSSetShader(own ?? (tex == null ? psGlass : psCard));
        Ctx.VSSetConstantBuffer(0, cb); Ctx.PSSetConstantBuffer(0, cb);
        Ctx.PSSetSampler(0, samp); Ctx.PSSetShaderResource(0, own != null ? tex : tex ?? desk ?? Main.DeskSrv);
        Ctx.OMSetBlendState(blend);
        Ctx.Draw(4, 0);
    }

    public static volatile int Fps = 30;
    public static IntPtr Wake;                      // event the UI loop waits on
    public static int Frames, Skipped; public static double CopyMs; public static bool Whole;

    /// <summary>A small picture of the bare desktop, for the previews in Settings.</summary>
    public static System.Windows.Media.Imaging.BitmapSource Wallpaper;
    public static void KeepWallpaper()
    {
        int w = Mon.W / 2, h = Mon.H / 2; byte[] b; lock (Lock) { using var t = Dev.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)w, (uint)h, 1, 1, BindFlags.ShaderResource)); Ctx.CopySubresourceRegion(t, 0, 0, 0, 0, Desk, 1); b = ReadBack(t, w, h); }
        for (int i = 3; i < b.Length; i += 4) b[i] = 255; var s = System.Windows.Media.Imaging.BitmapSource.Create(w, h, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, b, w * 4); s.Freeze(); Wallpaper = s;
    }

    /// <summary>Copies any BGRA texture back to memory (used for the built-in screenshot).</summary>
    public static byte[] ReadBack(ID3D11Texture2D t, int w, int h)
    {
        using var st = Dev.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)w, (uint)h, 1, 1, BindFlags.None, ResourceUsage.Staging, CpuAccessFlags.Read));
        Ctx.CopySubresourceRegion(st, 0, 0, 0, 0, t, 0);
        var m = Ctx.Map(st, 0, MapMode.Read); var b = new byte[w * h * 4];
        for (int y = 0; y < h; y++) Marshal.Copy(m.DataPointer + y * (int)m.RowPitch, b, y * w * 4, w * 4);
        Ctx.Unmap(st, 0); return b;
    }

    const string Hlsl = @"
cbuffer C:register(b0){ float4 rect,surf,desk,tint,p0,p1,p2,fill,tail; };
Texture2D T:register(t0); SamplerState S:register(s0);
struct V{ float4 pos:SV_Position; float2 lp:TEXCOORD0; };

V vs(uint id:SV_VertexID){
  float2 q=float2(id&1,id>>1)*2-1, h=rect.zw*.5;
  float2 lp=q*(h+p1.z*1.6+3+tail.y+tail.z);
  float c=cos(p2.z),s=sin(p2.z);
  float2 wp=float2(lp.x*c-lp.y*s,lp.x*s+lp.y*c)+rect.xy+h;
  V o; o.pos=float4(wp.x/surf.x*2-1,1-wp.y/surf.y*2,0,1); o.lp=lp; return o;
}

float4 full(uint id:SV_VertexID):SV_Position{ return float4(float2(id&1,id>>1)*float2(2,-2)+float2(-1,1),0,1); }
float4 half_(float4 p:SV_Position):SV_Target{ float w,h; T.GetDimensions(w,h); return T.SampleLevel(S,p.xy*2/float2(w,h),0); }

float box(float2 p,float2 b,float r,float n){
  float2 q=abs(p)-b+r, m=max(q,0);
  float l=n<2.05?length(m):pow(pow(m.x,n)+pow(m.y,n),1/n);
  return min(max(q.x,q.y),0)+l-r;
}
float shape(float2 p){
  float2 h=rect.zw*.5;
  float d=box(p,h,min(desk.z,min(h.x,h.y)),desk.w);
  if(tail.y>0){
    float2 q=p-float2(tail.x,h.y-tail.y*.15);
    float e=(abs(q.x)+abs(q.y))*.7071-tail.y*.72;
    float k=3; float g=saturate(.5+.5*(e-d)/k);
    d=lerp(e,d,g)-k*g*(1-g);
  }
  return d;
}
float3 back(float2 px,float r){
  if(r<.6) return T.SampleLevel(S,px/desk.xy,0).rgb;
  float lod=max(0,log2(r*.45)); float3 a=0; float w=0;
  [unroll] for(int i=0;i<22;i++){
    float k=sqrt((i+.5)/22.0), an=i*2.399963; float g=exp(-k*k*1.7);
    a+=T.SampleLevel(S,(px+float2(cos(an),sin(an))*k*r)/desk.xy,lod).rgb*g; w+=g;
  }
  return a/w;
}
float lumi(float3 c){ return dot(c,float3(.299,.587,.114)); }
float noise(float2 p){ return frac(52.9829189*frac(dot(p,float2(.06711056,.00583715)))); }

float4 glass(V i):SV_Target{
  float d=shape(i.lp);
  float aa=saturate(.5-d);
  float sa=0;
  if(p1.y>0){ // a wide soft shadow, plus a tight one right under the edge so the glass sits on something
    float ds=max(shape(i.lp-float2(0,p1.z*.30)),0)/(p1.z*.66), dc=max(shape(i.lp-float2(0,1.5)),0)/(p1.z*.20);
    sa=p1.y*(exp(-ds*ds)+.55*exp(-dc*dc))*(1-aa); float2 ed=min(i.pos.xy,surf.xy-i.pos.xy); sa*=smoothstep(0,p1.z*.9,min(ed.x,ed.y)); } // always gone before the window's own edge
  if(aa<=0) return float4(0,0,0,sa*p1.x);

  float2 e=float2(.8,0);
  float2 n=float2(shape(i.lp+e.xy)-shape(i.lp-e.xy),shape(i.lp+e.yx)-shape(i.lp-e.yx));
  n/=max(length(n),1e-4);
  float ins=max(-d,0);
  float t=1-saturate(ins/max(p0.y,.001));
  float bend=p0.z*(1-sqrt(saturate(1-t*t)));
  float2 px=i.pos.xy+surf.zw-n*bend;
  float3 c;
  if(bend>1&&p2.y>0){
    float2 o=n*bend*p2.y;
    c=float3(back(px-o,p0.x).r,back(px,p0.x).g,back(px+o,p0.x).b);
  } else c=back(px,p0.x);

  float L=lumi(c); c=max(lerp(L.xxx,c,p1.w),0);
  float2 mid=rect.xy+rect.zw*.5+surf.zw;
  float amb=lumi(T.SampleLevel(S,mid/desk.xy,6.5).rgb);
  float ta=saturate(tint.a+p2.x*smoothstep(.38,.85,max(amb,L*.8)));
  c=lerp(c,tint.rgb,ta);
  c+=p2.w;

  // thin bright edge, strongest where the light hits (top) and leaves (bottom)
  float edge=smoothstep(1.35,.25,abs(ins-.7));
  float ln=dot(n,normalize(float2(-.42,-.91))), top=saturate(ln), low=saturate(-ln), dl=abs(ln);
  float lit=p0.w*(.13+.95*top*top*top+.55*low*low*low*low);
  c=lerp(c,1,saturate(edge*lit*.52));
  float soft=1-L*.65;                                               // bright backgrounds need less added light
  c+=t*t*t*(.03+.075*top)*p0.w*soft;                               // light caught inside the rounded edge
  c+=low*low*t*(1-t)*.16*p0.w*soft;                                // and thrown across to the far side
  float v=saturate(i.lp.y/rect.w+.5);
  c+=(1-smoothstep(0,.62,v))*.030*p0.w*soft; c*=1-.07*p0.w*smoothstep(.55,1,v); // a gentle sheen from top to bottom

  c=lerp(c,fill.rgb,fill.a);
  c+=(noise(i.pos.xy)-.5)/255.0;
  float A=aa*p1.x;
  return float4(saturate(c)*A,A+sa*p1.x);
}

// A live window picture with a title strip, rounded corners, tilt, outline and shadow.
float4 card(V i):SV_Target{
  float2 h=rect.zw*.5; float d=shape(i.lp);
  float aa=saturate(.5-d);
  float ds=max(shape(i.lp-float2(0,p1.z*.3)),0)/(p1.z*.7); float sa=p1.y*exp(-ds*ds);
  float2 uv=(i.lp+h-float2(0,tail.w))/float2(rect.z,rect.w-tail.w);
  float3 c=tint.rgb;
  if(uv.y>=0){ float4 s=T.Sample(S,clamp(uv*float2(.994,.984)+float2(.003,.002),.002,.998)); c=lerp(tint.rgb,s.rgb,desk.x>0?1:s.a); }
  float ring=tail.z>0?saturate(.5-(abs(d-tail.z*.5-1)-tail.z*.5)):0;
  float a=aa; float3 o=c*a;
  o=o*(1-ring*fill.a)+fill.rgb*ring*fill.a; a=a*(1-ring*fill.a)+ring*fill.a;
  a=a+(1-a)*sa;
  return float4(o,a)*p1.x;
}
";
}
