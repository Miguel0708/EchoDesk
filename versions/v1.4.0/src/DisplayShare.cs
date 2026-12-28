using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Windows.Forms;

namespace EchoDesk {
 // One explicitly approved Windows display, one viewer, in-memory frames only.
 internal sealed class DisplayShare {
  internal sealed class MonitorInfo {
   public string id {get;set;} public string label {get;set;}
   public bool primary {get;set;} public bool virtualDisplay {get;set;} public int x {get;set;} public int y {get;set;}
   public int width {get;set;} public int height {get;set;}
   internal Rectangle Bounds {get{return new Rectangle(x,y,width,height);}}
  }
  internal sealed class Status {
   public bool enabled {get;set;} public bool busy {get;set;} public bool touch {get;set;}
   public string selected {get;set;} public string label {get;set;}
   public int minutes {get;set;} public MonitorInfo[] displays {get;set;}
  }
  internal sealed class Lease {
   public string token {get;set;} public string label {get;set;} public bool touch {get;set;}
  }
  internal sealed class ShareError:Exception {
   internal readonly int Code;
   internal ShareError(int code,string message):base(message){Code=code;}
  }
  readonly object gate=new object(), captureGate=new object();
  MonitorInfo selected; DateTime expires, lastRequest;
  string token; long generation; long lastFrame; long lastTopologyCheck;
  bool touchAllowed,streaming; DateTime lastInput; long lastSequence;
  readonly DisplayPointer pointer=new DisplayPointer();
  readonly System.Threading.Timer watchdog;
  internal void Dispose(){if(watchdog!=null)watchdog.Dispose();Stop();}
  void ResetInput(){pointer.Release();lastSequence=0;}
  void Tick(){lock(gate){if(selected!=null&&now()>=expires){StopLocked();return;}if(token!=null&&(now()-lastRequest).TotalSeconds>=10){ResetInput();token=null;streaming=false;generation++;}if((now()-lastInput).TotalSeconds>=2)pointer.Release();}}

  readonly Func<MonitorInfo[]> enumerate;
  readonly Func<Rectangle,int,int,int,byte[]> grab;
  readonly Func<DateTime> now;
  internal DisplayShare():this(Enumerate,Capture,()=>DateTime.UtcNow){watchdog=new System.Threading.Timer(_=>Tick(),null,500,500);}
  internal DisplayShare(Func<MonitorInfo[]> monitors,Func<Rectangle,int,int,int,byte[]> capture,Func<DateTime> clock){
   enumerate=monitors;grab=capture;now=clock;
  }
  internal static MonitorInfo[] Enumerate(){
   return Screen.AllScreens.OrderByDescending(s=>s.Primary).ThenBy(s=>s.DeviceName).Select(s=>new MonitorInfo{
    id=s.DeviceName,label=(s.Primary?"Principal":VirtualMonitor.IsVirtual(s.DeviceName)?"Virtual":"Adicional")+" · "+s.DeviceName.Replace(@"\\.\","")+" · "+s.Bounds.Width+" × "+s.Bounds.Height,
    primary=s.Primary,virtualDisplay=VirtualMonitor.IsVirtual(s.DeviceName),x=s.Bounds.X,y=s.Bounds.Y,width=s.Bounds.Width,height=s.Bounds.Height
   }).ToArray();
  }
  static bool Same(MonitorInfo a,MonitorInfo b){return a!=null&&b!=null&&a.id==b.id&&a.Bounds==b.Bounds&&a.primary==b.primary;}
  void StopLocked(){ResetInput();touchAllowed=false;streaming=false;selected=null;token=null;expires=DateTime.MinValue;generation++;}
  void Advance(bool checkMonitor=true){
   DateTime current=now();
   if(selected!=null&&(current>=expires||(checkMonitor&&!enumerate().Any(m=>Same(m,selected)))))StopLocked();
   if(token!=null&&(current-lastRequest).TotalSeconds>=10){ResetInput();streaming=false;token=null;generation++;}
  }
  internal Status GetStatus(bool admin){
   lock(gate){Advance();return new Status{enabled=selected!=null,busy=token!=null,touch=touchAllowed,
    selected=admin&&selected!=null?selected.id:null,label=selected==null?null:selected.label,
    minutes=selected==null?0:Math.Max(1,(int)Math.Ceiling((expires-now()).TotalMinutes)),
    displays=admin?enumerate():new MonitorInfo[0]};}
  }
  internal void Enable(string id,bool touch=false){
   lock(gate){var m=enumerate().FirstOrDefault(x=>x.id==id);
    if(m==null||m.width<=0||m.height<=0)throw new ShareError(400,"La pantalla ya no está disponible. Actualiza la lista.");
    StopLocked();selected=m;touchAllowed=touch;expires=now().AddHours(2);
   }
  }
  internal void Stop(){lock(gate)StopLocked();}
  internal Lease Start(){
   lock(gate){Advance();if(selected==null)throw new ShareError(403,"Activa una pantalla desde EchoDesk en el PC.");
    if(token!=null)throw new ShareError(429,"Otra pantalla está conectada. Cierra el visor o espera diez segundos.");
    byte[] bytes=new byte[24];using(var rng=RandomNumberGenerator.Create())rng.GetBytes(bytes);
    token=BitConverter.ToString(bytes).Replace("-","").ToLowerInvariant();
    lastRequest=now();generation++;return new Lease{token=token,label=selected.label,touch=touchAllowed};
   }
  }
  internal void End(string key){lock(gate){if(!String.IsNullOrEmpty(key)&&token==key){ResetInput();streaming=false;token=null;generation++;}}}
  internal static Size SizeFor(Rectangle input,int maxWidth,int maxHeight){
   if(input.Width<=0||input.Height<=0||maxWidth<=0||maxHeight<=0)throw new ArgumentException("Dimensiones inválidas.");
   double factor=Math.Min(1.0,Math.Min((double)maxWidth/input.Width,(double)maxHeight/input.Height));
   return new Size(Math.Max(1,(int)Math.Round(input.Width*factor)),Math.Max(1,(int)Math.Round(input.Height*factor)));
  }
  internal static int[] Preset(string name){
   switch(name){
    case "tiny":return new[]{480,300,40};
    case "fast":return new[]{640,400,48};
    case "smooth":return new[]{800,480,59};
    case "balanced":return new[]{960,600,70};
    case "sharp":return new[]{1280,720,80};
    case "hd":return new[]{1920,1080,78};
    default:throw new ShareError(400,"Perfil de calidad inválido.");
   }
  }
  void Require(string key,bool checkMonitor=true){Advance(checkMonitor);if(selected==null)throw new ShareError(403,"El PC ha detenido la pantalla compartida.");
   if(String.IsNullOrEmpty(key)||token!=key)throw new ShareError(409,"La sesión de pantalla terminó. Pulsa Conectar.");
  }
  internal static int Fps(int value){if(value!=15&&value!=30&&value!=45&&value!=60)throw new ShareError(400,"FPS inválidos.");return value;}
  internal void Input(string key,string action,double x,double y,long sequence){
   lock(gate){Require(key);if(!touchAllowed)throw new ShareError(403,"Control táctil no autorizado en el PC.");
    if(sequence<=lastSequence)return;
    pointer.Action(selected.Bounds,action,x,y);lastSequence=sequence;lastInput=now();
   }
  }
  internal void BeginStream(string key){lock(gate){Require(key);if(streaming)throw new ShareError(429,"Ya hay una transmisión.");streaming=true;}}
  internal void EndStream(string key){lock(gate){if(token==key){streaming=false;ResetInput();token=null;generation++;}}}
  internal byte[] Frame(string key,string preset){return Frame(key,preset,30,false);}
  internal byte[] Frame(string key,string preset,int fps,bool forStream){
   int[] p=Preset(preset);Fps(fps);MonitorInfo monitor;long gen;
   lock(gate){long ticksNow=Stopwatch.GetTimestamp();bool check=!forStream||ticksNow-lastTopologyCheck>=Stopwatch.Frequency;Require(key,check);if(check)lastTopologyCheck=ticksNow;if(streaming!=forStream)throw new ShareError(429,"Transmisión ocupada.");monitor=selected;gen=generation;lastRequest=now();}
   // Drop simultaneous requests rather than queue captured images.
   if(!Monitor.TryEnter(captureGate))throw new ShareError(429,"Fotograma ocupado. Intenta nuevamente.");
   try{
    // Rate limit independently of the client request rate.
    long ticks=Stopwatch.GetTimestamp();long minimum=Stopwatch.Frequency/fps;
    if(lastFrame!=0&&ticks-lastFrame<minimum)Thread.Sleep((int)Math.Ceiling((minimum-(ticks-lastFrame))*1000.0/Stopwatch.Frequency));
    lock(gate){Require(key,!forStream);if(gen!=generation)throw new ShareError(409,"La pantalla cambió.");lastRequest=now();}
    lastFrame=Stopwatch.GetTimestamp();
    Size size=SizeFor(monitor.Bounds,p[0],p[1]);byte[] data;
    try{data=grab(monitor.Bounds,size.Width,size.Height,p[2]);}
    catch(Exception){throw new ShareError(500,"No se pudo capturar la pantalla. Comprueba que Windows esté desbloqueado y el monitor siga activo.");}
    lock(gate){Require(key,!forStream);if(gen!=generation)throw new ShareError(409,"La pantalla cambió.");lastRequest=now();}
    return data;
   }finally{Monitor.Exit(captureGate);}
  }
  // Stretch directly from the desktop device context into the small JPEG surface;
  // avoids a full-resolution bitmap allocation and resize on every frame.
  static readonly ImageCodecInfo Jpeg=ImageCodecInfo.GetImageEncoders().First(x=>x.FormatID==ImageFormat.Jpeg.Guid);
  internal static byte[] Capture(Rectangle rect,int width,int height,int quality){
   using(var bmp=new Bitmap(width,height,PixelFormat.Format24bppRgb)){
    using(var g=Graphics.FromImage(bmp)){
     IntPtr target=g.GetHdc(),source=IntPtr.Zero;
     try {
      source=GetDC(IntPtr.Zero);if(source==IntPtr.Zero)throw new InvalidOperationException();
      SetStretchBltMode(target,quality<=59?3:4);SetBrushOrgEx(target,0,0,IntPtr.Zero);
      if(!StretchBlt(target,0,0,width,height,source,rect.X,rect.Y,rect.Width,rect.Height,0x40CC0020))
       throw new InvalidOperationException();
      DrawCursor(target,rect,width,height);
     }finally{if(source!=IntPtr.Zero)ReleaseDC(IntPtr.Zero,source);g.ReleaseHdc(target);}
    }
    using(var parameters=new EncoderParameters(1))using(var ms=new MemoryStream()){
     parameters.Param[0]=new EncoderParameter(System.Drawing.Imaging.Encoder.Quality,(long)quality);
     bmp.Save(ms,Jpeg,parameters);return ms.ToArray();
    }
   }
  }
  static void DrawCursor(IntPtr dc,Rectangle rect,int width,int height){
   var cursor=new CURSORINFO{size=Marshal.SizeOf(typeof(CURSORINFO))};
   if(!GetCursorInfo(ref cursor)||(cursor.flags&1)==0||!rect.Contains(cursor.position.x,cursor.position.y))return;
   ICONINFO icon;
   if(!GetIconInfo(cursor.handle,out icon))return;
   try{
    double sx=(double)width/rect.Width,sy=(double)height/rect.Height;
    int x=(int)Math.Round((cursor.position.x-rect.X-icon.hotX)*sx),y=(int)Math.Round((cursor.position.y-rect.Y-icon.hotY)*sy);
    DrawIconEx(dc,x,y,cursor.handle,Math.Max(8,(int)Math.Round(GetSystemMetrics(13)*sx)),Math.Max(8,(int)Math.Round(GetSystemMetrics(14)*sy)),0,IntPtr.Zero,3);
   }finally{if(icon.mask!=IntPtr.Zero)DeleteObject(icon.mask);if(icon.color!=IntPtr.Zero)DeleteObject(icon.color);}
  }
  internal static void SetDpi(){
   // Coordinates must be physical pixels across mixed-DPI screens. Old Windows falls back safely.
   try{if(SetProcessDpiAwarenessContext(new IntPtr(-4)))return;}catch(EntryPointNotFoundException){}
   try{SetProcessDPIAware();}catch(EntryPointNotFoundException){}
  }
  [StructLayout(LayoutKind.Sequential)] struct POINT{public int x,y;}
  [StructLayout(LayoutKind.Sequential)] struct CURSORINFO{public int size,flags;public IntPtr handle;public POINT position;}
  [StructLayout(LayoutKind.Sequential)] struct ICONINFO{[MarshalAs(UnmanagedType.Bool)]public bool isIcon;public int hotX,hotY;public IntPtr mask,color;}
  [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr value);
  [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr window);
  [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr window,IntPtr dc);
  [DllImport("gdi32.dll")] static extern int SetStretchBltMode(IntPtr dc,int mode);
  [DllImport("gdi32.dll")] static extern bool SetBrushOrgEx(IntPtr dc,int x,int y,IntPtr old);
  [DllImport("gdi32.dll")] static extern bool StretchBlt(IntPtr dst,int dx,int dy,int dw,int dh,IntPtr src,int sx,int sy,int sw,int sh,uint op);
  [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CURSORINFO info);
  [DllImport("user32.dll")] static extern bool GetIconInfo(IntPtr icon,out ICONINFO info);
  [DllImport("user32.dll")] static extern bool DrawIconEx(IntPtr dc,int x,int y,IntPtr icon,int w,int h,int step,IntPtr brush,int flags);
  [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
  [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
 }
}
