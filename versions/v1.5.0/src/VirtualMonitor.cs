using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace EchoDesk {
 // Uses an independently installed, signed VirtualDrivers driver. No unsigned driver,
 // registry overrides, boot changes, downloaded executables or silent elevation.
 internal static class VirtualMonitor {
  internal const string DriverPage="https://github.com/VirtualDrivers/Virtual-Display-Driver/releases/latest";
  static readonly object changeGate=new object();
  [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
  struct DISPLAY_DEVICE {
   public int cb;
   [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)] public string DeviceName;
   [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string DeviceString;
   public int StateFlags;
   [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string DeviceID;
   [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string DeviceKey;
  }
  [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
  struct DEVMODE {
   [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)] public string dmDeviceName;
   public short dmSpecVersion,dmDriverVersion,dmSize,dmDriverExtra;
   public int dmFields,dmPositionX,dmPositionY,dmDisplayOrientation,dmDisplayFixedOutput;
   public short dmColor,dmDuplex,dmYResolution,dmTTOption,dmCollate;
   [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)] public string dmFormName;
   public short dmLogPixels;
   public int dmBitsPerPel,dmPelsWidth,dmPelsHeight,dmDisplayFlags,dmDisplayFrequency,dmICMMethod,dmICMIntent,dmMediaType,dmDitherType,dmReserved1,dmReserved2,dmPanningWidth,dmPanningHeight;
  }
  internal sealed class Mode {
   public int width {get;set;} public int height {get;set;} public int hz {get;set;}
   public string key {get{return width+"x"+height+"@"+hz;}}
  }
  static DISPLAY_DEVICE Device(){return new DISPLAY_DEVICE{cb=Marshal.SizeOf(typeof(DISPLAY_DEVICE))};}
  static DEVMODE DevMode(){return new DEVMODE{dmSize=(short)Marshal.SizeOf(typeof(DEVMODE))};}
  internal static bool IsVirtual(string id) {
   try {
    for(uint i=0;i<64;i++){
     var d=Device();if(!EnumDisplayDevices(null,i,ref d,0))break;
     if(d.DeviceName!=id)continue;
     return KnownDriver(d.DeviceString,d.DeviceID);
    }
   }catch{}
   return false;
  }
  internal static bool KnownDriver(string name,string id){
   string s=(name+" "+id).ToLowerInvariant();
   return s.Contains("mttvdd")||s.Contains("mtt virtual display")||s.Contains("virtual display driver");
  }
  internal static void Extend(){
   Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"DisplaySwitch.exe"),"/extend"){UseShellExecute=false,CreateNoWindow=true});
  }
  internal static void Create(){
   lock(changeGate){
    if(DisplayShare.Enumerate().Any(m=>m.virtualDisplay&&!m.primary))return;
    // The published VDD protocol: one UTF-16LE command per connection.
    // Require the upstream driver and never reduce an existing active virtual count.
    try{
     using(var pipe=new NamedPipeClientStream(".","MTTVirtualDisplayPipe",PipeDirection.InOut,PipeOptions.Asynchronous,TokenImpersonationLevel.Identification)){
      pipe.Connect(2500);
      var bytes=Encoding.Unicode.GetBytes("SETDISPLAYCOUNT 1");
      var write=pipe.WriteAsync(bytes,0,bytes.Length);
      if(!write.Wait(2500))throw new IOException("Tiempo de espera.");
     }
    }catch{throw new DisplayShare.ShareError(409,"Instala y abre Virtual Driver Control firmado; activa un monitor virtual y vuelve a intentarlo. No desactives Secure Boot.");}
    Extend();
    for(int i=0;i<18;i++){
     Thread.Sleep(500);
     if(DisplayShare.Enumerate().Any(m=>m.virtualDisplay&&!m.primary))return;
    }
    throw new DisplayShare.ShareError(409,"Se solicitó el monitor, pero Windows no lo detecta aún. Comprueba Driver online y el número de pantallas en Virtual Driver Control; pulsa Actualizar.");
   }
  }
  static Screen Secondary(string id){
   var screen=Screen.AllScreens.FirstOrDefault(s=>s.DeviceName==id&&!s.Primary);
   if(screen==null)throw new DisplayShare.ShareError(400,"Selecciona una pantalla adicional activa, no la principal.");
   return screen;
  }
  static IEnumerable<DEVMODE> RawModes(string id){
   for(int i=0;i<4096;i++){
    var mode=DevMode();if(!EnumDisplaySettings(id,i,ref mode))yield break;
    if(mode.dmBitsPerPel>=24&&mode.dmPelsWidth>=320&&mode.dmPelsHeight>=240&&mode.dmDisplayFrequency>=24)yield return mode;
   }
  }
  internal static Mode[] Modes(string id){
   Secondary(id);
   return RawModes(id).Select(m=>new Mode{width=m.dmPelsWidth,height=m.dmPelsHeight,hz=m.dmDisplayFrequency})
    .GroupBy(m=>m.key).Select(g=>g.First()).OrderBy(m=>m.width).ThenBy(m=>m.height).ThenBy(m=>m.hz).Take(1200).ToArray();
  }
  internal static void Apply(string id,string key){
   lock(changeGate){
    Secondary(id);
    var old=DevMode();if(!EnumDisplaySettings(id,-1,ref old))throw new DisplayShare.ShareError(409,"No se pudo leer el modo actual.");
    var modes=RawModes(id).Where(m=>m.dmPelsWidth+"x"+m.dmPelsHeight+"@"+m.dmDisplayFrequency==key).ToArray();
    if(modes.Length==0)throw new DisplayShare.ShareError(400,"Modo no admitido por Windows.");
    var mode=old;mode.dmPelsWidth=modes[0].dmPelsWidth;mode.dmPelsHeight=modes[0].dmPelsHeight;mode.dmDisplayFrequency=modes[0].dmDisplayFrequency;
    mode.dmFields=0x80000|0x100000|0x400000;
    if(ChangeDisplaySettingsEx(id,ref mode,IntPtr.Zero,2,IntPtr.Zero)!=0)throw new DisplayShare.ShareError(409,"Windows rechazó esta resolución.");
    // Temporary mode: never persist to registry or change primary/topology.
    if(ChangeDisplaySettingsEx(id,ref mode,IntPtr.Zero,0,IntPtr.Zero)!=0)throw new DisplayShare.ShareError(409,"No se pudo aplicar la resolución.");
   }
  }
  [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool EnumDisplayDevices(string device,uint index,ref DISPLAY_DEVICE data,uint flags);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool EnumDisplaySettings(string device,int index,ref DEVMODE data);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int ChangeDisplaySettingsEx(string device,ref DEVMODE mode,IntPtr hwnd,uint flags,IntPtr param);
 }
 // Mouse emulation from touch, restricted to the locally approved monitor.
 internal sealed class DisplayPointer {
  bool held;
  internal static System.Drawing.Point Map(System.Drawing.Rectangle bounds,double x,double y){
   if(Double.IsNaN(x)||Double.IsNaN(y)||Double.IsInfinity(x)||Double.IsInfinity(y)||x<0||x>1||y<0||y>1)throw new DisplayShare.ShareError(400,"Coordenadas inválidas.");
   return new System.Drawing.Point(bounds.X+(int)Math.Round(x*(bounds.Width-1)),bounds.Y+(int)Math.Round(y*(bounds.Height-1)));
  }
  internal void Release(){if(held){held=false;Mouse(4,0);}}
  internal void Action(System.Drawing.Rectangle bounds,string action,double x,double y){
   if(action=="cancel"){Release();return;}
   if(action!="click"&&action!="right"&&action!="down"&&action!="move"&&action!="up"&&action!="scrollUp"&&action!="scrollDown")throw new DisplayShare.ShareError(400,"Gesto inválido.");
   var p=Map(bounds,x,y);
   if(!SetCursorPos(p.X,p.Y))throw new DisplayShare.ShareError(409,"Windows no permitió mover el puntero.");
   if(action=="down"){if(!held){Mouse(2,0);held=true;}}
   else if(action=="up")Release();
   else if(action=="click"){Release();Mouse(2,0);Mouse(4,0);}
   else if(action=="right"){Release();Mouse(8,0);Mouse(16,0);}
   else if(action=="scrollUp"||action=="scrollDown"){Release();Mouse(0x800,action=="scrollUp"?120:-120);}
  }
  // mouse_event has the same pointer-sized final argument on x86 and x64.
  static void Mouse(uint flags,int data){mouse_event(flags,0,0,unchecked((uint)data),UIntPtr.Zero);}
  [DllImport("user32.dll")] static extern bool SetCursorPos(int x,int y);
  [DllImport("user32.dll")] static extern void mouse_event(uint flags,uint dx,uint dy,uint data,UIntPtr extra);
 }
}
