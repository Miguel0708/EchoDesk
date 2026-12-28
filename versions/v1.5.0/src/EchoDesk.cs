using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Windows.Automation;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Windows.Foundation;
using Windows.Media;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace EchoDesk {
 public class ButtonDef { public string id {get;set;} public string label {get;set;} public string icon {get;set;} public string color {get;set;} public string action {get;set;} public string target {get;set;} public string args {get;set;} public string menu {get;set;} public bool? autoIcon {get;set;} public string image {get;set;} }
 public class Profile { public string id {get;set;} public string name {get;set;} public List<ButtonDef> buttons {get;set;} public bool submenu {get;set;} public bool spotify {get;set;} }
 public class Settings { public int schema {get;set;} public string pin {get;set;} public string secret {get;set;} public List<Profile> profiles {get;set;} }
 internal class AppContext : ApplicationContext {
  readonly NotifyIcon tray; readonly Server server; readonly Icon trayIcon; readonly EventWaitHandle showSignal; readonly System.Windows.Forms.Timer timer; DesktopWindow window;
  public AppContext(Server s, bool silent,EventWaitHandle signal) { server=s;showSignal=signal; trayIcon=LoadAppIcon(); var menu=new ContextMenuStrip(); menu.Items.Add("Abrir EchoDesk",null,(o,e)=>Open()); menu.Items.Add("Direcciones y PIN",null,(o,e)=>MessageBox.Show(server.Info(),"EchoDesk",MessageBoxButtons.OK,MessageBoxIcon.Information)); menu.Items.Add("Detener pantalla compartida",null,(o,e)=>{server.StopDisplay();MessageBox.Show("La pantalla compartida está desactivada.","EchoDesk");}); menu.Items.Add("Salir",null,(o,e)=>ExitThread()); tray=new NotifyIcon{Icon=trayIcon,Text="EchoDesk · Control de PC",Visible=true,ContextMenuStrip=menu};tray.DoubleClick+=(o,e)=>Open();timer=new System.Windows.Forms.Timer{Interval=300};timer.Tick+=(o,e)=>{if(showSignal.WaitOne(0))Open();};timer.Start();if(!silent)Open(); }
  static Icon LoadAppIcon(){try{return Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? (Icon)SystemIcons.Application.Clone();}catch{return (Icon)SystemIcons.Application.Clone();}}
  void Open(){try{if(window==null||window.IsDisposed)window=new DesktopWindow(server,trayIcon);window.Show();if(window.WindowState==FormWindowState.Minimized)window.WindowState=FormWindowState.Normal;window.Activate();window.BringToFront();}catch(Exception e){MessageBox.Show(e.Message,"EchoDesk");}}
  protected override void ExitThreadCore(){timer.Stop();timer.Dispose();if(window!=null){window.Quit();window.Dispose();}tray.Visible=false;tray.Dispose();trayIcon.Dispose();server.Dispose();base.ExitThreadCore();}
 }
 static class Program {
  [STAThread] static void Main(string[] args){DisplayShare.SetDpi();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);bool first;using(var signal=new EventWaitHandle(false,EventResetMode.AutoReset,"Local\\EchoDesk.ShowWindow.1"))using(var mutex=new Mutex(true,"Local\\EchoDesk.ControlPC.1",out first)){if(!first){if(!args.Contains("--silent"))signal.Set();return;}try{using(var s=new Server()){s.Start();Application.Run(new AppContext(s,args.Contains("--silent"),signal));}}catch(Exception e){MessageBox.Show("No se pudo iniciar EchoDesk.\n"+e.Message,"EchoDesk",MessageBoxButtons.OK,MessageBoxIcon.Error);}}}
 }
 sealed class Server : IDisposable {
  public static readonly string Dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"EchoDesk","data");
  readonly object sync=new object(); readonly object actionSync=new object(); readonly JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=2097152,RecursionLimit=32};
  readonly Dictionary<string,List<DateTime>> attempts=new Dictionary<string,List<DateTime>>(); readonly Queue<DateTime> globalAttempts=new Queue<DateTime>();
  readonly Semaphore slots=new Semaphore(24,24); readonly byte[] html,brandPng; Settings cfg; Dictionary<string,byte[]> icons=new Dictionary<string,byte[]>(); TcpListener listener; Thread thread; volatile bool disposed; int port; readonly Metrics metrics=new Metrics(); readonly BatteryHub batteries=new BatteryHub(); readonly DisplayShare display=new DisplayShare();
  public Server(){Directory.CreateDirectory(Dir);html=Resource("dashboard.html");brandPng=Resource("brand.png");Load();icons=AppIcons.Build(cfg.profiles);}
  static byte[] Resource(string name){using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream(name)){if(s==null)throw new Exception("Falta un recurso de EchoDesk: "+name);using(var m=new MemoryStream()){s.CopyTo(m);return m.ToArray();}}}
  public string LocalUrl {get{return "http://127.0.0.1:"+port+"/";}}
  public string[] Addresses(){var a=new List<string>();foreach(var n in NetworkInterface.GetAllNetworkInterfaces()) if(n.OperationalStatus==OperationalStatus.Up) foreach(var u in n.GetIPProperties().UnicastAddresses) if(u.Address.AddressFamily==AddressFamily.InterNetwork && Private(u.Address)) a.Add("http://"+u.Address+":"+port+"/"); return a.Distinct().ToArray();}
  public class ConnectionInfo{public string url{get;set;}public string type{get;set;}public string name{get;set;}public bool preferred{get;set;}}
  public ConnectionInfo[] Connections(){var rows=new List<ConnectionInfo>();try{foreach(var n in NetworkInterface.GetAllNetworkInterfaces()){if(n.OperationalStatus!=OperationalStatus.Up||n.NetworkInterfaceType==NetworkInterfaceType.Loopback)continue;try{var p=n.GetIPProperties();bool gateway=p.GatewayAddresses.Any(g=>g.Address.AddressFamily==AddressFamily.InterNetwork&&!g.Address.Equals(IPAddress.Any));string type=n.NetworkInterfaceType==NetworkInterfaceType.Wireless80211?"Wi-Fi":n.NetworkInterfaceType==NetworkInterfaceType.Ethernet||n.NetworkInterfaceType==NetworkInterfaceType.GigabitEthernet||n.NetworkInterfaceType==NetworkInterfaceType.FastEthernetFx||n.NetworkInterfaceType==NetworkInterfaceType.FastEthernetT?"Ethernet":"Otra red";foreach(var u in p.UnicastAddresses)if(u.Address.AddressFamily==AddressFamily.InterNetwork&&Private(u.Address))rows.Add(new ConnectionInfo{url="http://"+u.Address+":"+port+"/",type=type,name=n.Name,preferred=gateway&&type!="Otra red"});}catch{}}}catch{}return rows.OrderByDescending(r=>r.preferred).ThenBy(r=>r.type=="Otra red"?1:0).ThenBy(r=>r.name).ThenBy(r=>r.url).GroupBy(r=>r.url).Select(g=>g.First()).ToArray();}
  public string Info(){lock(sync){return "Abre Silk en Alexa e introduce una dirección de tu red Wi-Fi:\n\n"+String.Join("\n",Addresses())+"\n\nPIN: "+cfg.pin+"\n\nConfigurador: "+LocalUrl;}}
  public void Start(){for(int p=8765;p<=8784;p++){try{listener=new TcpListener(IPAddress.Any,p);listener.Start(32);port=p;break;}catch(SocketException){if(listener!=null)listener.Stop();listener=null;}}if(listener==null)throw new Exception("Todos los puertos 8765–8784 están ocupados."); File.WriteAllText(Path.Combine(Dir,"port.txt"),port.ToString());metrics.Start();batteries.Start();Microsoft.Win32.SystemEvents.SessionSwitch+=OnSessionSwitch;Microsoft.Win32.SystemEvents.DisplaySettingsChanged+=OnDisplayChanged;thread=new Thread(Accept){IsBackground=true};thread.Start();}
  void OnSessionSwitch(object sender,Microsoft.Win32.SessionSwitchEventArgs e){if(e.Reason==Microsoft.Win32.SessionSwitchReason.SessionLock||e.Reason==Microsoft.Win32.SessionSwitchReason.SessionLogoff)display.Stop();}
  void OnDisplayChanged(object sender,EventArgs e){display.Stop();}
  public void StopDisplay(){display.Stop();}
  public void Dispose(){display.Dispose();Microsoft.Win32.SystemEvents.SessionSwitch-=OnSessionSwitch;Microsoft.Win32.SystemEvents.DisplaySettingsChanged-=OnDisplayChanged;disposed=true;if(listener!=null)listener.Stop();metrics.Dispose();batteries.Dispose();}
  static double Number(Dictionary<string,object> body,string name){
   object x;if(!body.TryGetValue(name,out x)||!(x is int||x is long||x is double||x is decimal))throw new DisplayShare.ShareError(400,"Dato numérico inválido.");
   double d=Convert.ToDouble(x,CultureInfo.InvariantCulture);if(Double.IsNaN(d)||Double.IsInfinity(d))throw new DisplayShare.ShareError(400,"Dato numérico inválido.");return d;
  }
  static int IntValue(Dictionary<string,object> body,string name){double d=Number(body,name);if(d<0||d>Int32.MaxValue||Math.Truncate(d)!=d)throw new DisplayShare.ShareError(400,"Número entero inválido.");return (int)d;}
  static bool Private(IPAddress ip){byte[] b=ip.GetAddressBytes();return b.Length==4 && (b[0]==10 || (b[0]==172&&b[1]>=16&&b[1]<=31)||(b[0]==192&&b[1]==168)||(b[0]==169&&b[1]==254));}
  static bool LocalPeer(IPAddress ip){if(IPAddress.IsLoopback(ip))return true;if(!Private(ip))return false;byte[] b=ip.GetAddressBytes();foreach(var n in NetworkInterface.GetAllNetworkInterfaces())if(n.OperationalStatus==OperationalStatus.Up)foreach(var u in n.GetIPProperties().UnicastAddresses){if(u.Address.AddressFamily!=AddressFamily.InterNetwork||u.IPv4Mask==null)continue;byte[] a=u.Address.GetAddressBytes(),m=u.IPv4Mask.GetAddressBytes();if(m.All(x=>x==0))continue;bool ok=true;for(int i=0;i<4;i++)if((a[i]&m[i])!=(b[i]&m[i]))ok=false;if(ok)return true;}return false;}
  bool ValidHost(string h,bool admin){if(String.IsNullOrEmpty(h))return false;h=h.ToLowerInvariant();if(h=="127.0.0.1:"+port||h=="localhost:"+port)return admin;return Addresses().Any(a=>a=="http://"+h+"/");}
  void Accept(){while(!disposed){try{var c=listener.AcceptTcpClient();if(!slots.WaitOne(0)){c.Close();continue;}ThreadPool.QueueUserWorkItem(o=>{try{using(c){Handle(c);}}catch{}finally{slots.Release();}});}catch(SocketException){if(disposed)return;}catch(ObjectDisposedException){return;}}}
  static string ReadLine(Stream s,int max){var b=new List<byte>();while(b.Count<=max){int n=s.ReadByte();if(n<0)throw new EndOfStreamException();if(n==10)return Encoding.ASCII.GetString(b.ToArray()).TrimEnd('\r');b.Add((byte)n);}throw new InvalidDataException();}
  static byte[] ReadBody(Stream s,int len){var b=new byte[len];int n=0;while(n<len){int read=s.Read(b,n,len-n);if(read==0)throw new EndOfStreamException();n+=read;}return b;}
  static void Send(Stream s,int code,string type,byte[] data,string cookie=null,bool keepAlive=false){string status=code==200?"OK":code==400?"Bad Request":code==401?"Unauthorized":code==403?"Forbidden":code==404?"Not Found":code==409?"Conflict":code==429?"Too Many Requests":code==500?"Internal Server Error":"Error";string h="HTTP/1.1 "+code+" "+status+"\r\nContent-Type: "+type+"\r\nContent-Length: "+data.Length+"\r\nConnection: "+(keepAlive?"keep-alive":"close")+"\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nX-Frame-Options: DENY\r\nReferrer-Policy: no-referrer\r\nContent-Security-Policy: default-src 'self'; script-src 'self' 'unsafe-inline'; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'\r\n"+(cookie==null?"":"Set-Cookie: "+cookie+"\r\n")+"\r\n";byte[] header=Encoding.ASCII.GetBytes(h);s.Write(header,0,header.Length);s.Write(data,0,data.Length);}
  void Reply(Stream s,int code,object obj,string cookie=null){byte[] b;lock(sync)b=Encoding.UTF8.GetBytes(json.Serialize(obj));Send(s,code,"application/json; charset=utf-8",b,cookie);}
  void Err(Stream s,int code,string msg){Reply(s,code,new{ok=false,error=msg});}
  // The existing byte-at-a-time HTTP parser now reads from a small socket
  // buffer, avoiding a network syscall per header byte on the frame path.
  sealed class BufferedConnection:Stream {
   readonly Stream transport;readonly byte[] buffer=new byte[4096];int pos,available;
   internal BufferedConnection(Stream transport){this.transport=transport;}
   public override bool CanRead{get{return true;}} public override bool CanWrite{get{return true;}} public override bool CanSeek{get{return false;}}
   public override long Length{get{throw new NotSupportedException();}}
   public override long Position{get{throw new NotSupportedException();}set{throw new NotSupportedException();}}
   public override int ReadByte(){if(pos>=available){available=transport.Read(buffer,0,buffer.Length);pos=0;if(available==0)return -1;}return buffer[pos++];}
   public override int Read(byte[] output,int offset,int count){if(count==0)return 0;if(pos<available){int n=Math.Min(count,available-pos);System.Buffer.BlockCopy(buffer,pos,output,offset,n);pos+=n;return n;}return transport.Read(output,offset,count);}
   public override void Write(byte[] input,int offset,int count){transport.Write(input,offset,count);}
   public override void Flush(){transport.Flush();}
   public override long Seek(long offset,SeekOrigin origin){throw new NotSupportedException();}
   public override void SetLength(long length){throw new NotSupportedException();}
  }
  void Handle(TcpClient c){c.ReceiveTimeout=5000;c.SendTimeout=5000;c.NoDelay=true;c.SendBufferSize=65536;var ip=((IPEndPoint)c.Client.RemoteEndPoint).Address;bool admin=IPAddress.IsLoopback(ip);using(var stream=c.GetStream()){var connection=new BufferedConnection(stream);while(!disposed&&HandleRequest(connection,ip,admin)){} }}
  bool HandleRequest(Stream stream,IPAddress ip,bool admin){if(!LocalPeer(ip)){Err(stream,403,"Solo disponible en tu red local.");return false;}string[] request=ReadLine(stream,2048).Split(' ');if(request.Length!=3||!request[1].StartsWith("/")){Err(stream,400,"Solicitud inválida.");return false;}string method=request[0],path=request[1].Split('?')[0];var h=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);int total=0;for(;;){string l=ReadLine(stream,4096);total+=l.Length;if(total>16384){Err(stream,400,"Encabezados demasiado grandes.");return false;}if(l=="")break;int idx=l.IndexOf(':');if(idx<1){Err(stream,400,"Solicitud inválida.");return false;}string k=l.Substring(0,idx).Trim();if(h.ContainsKey(k)){Err(stream,400,"Encabezado duplicado.");return false;}h[k]=l.Substring(idx+1).Trim();}string host=Get(h,"Host");if(!ValidHost(host,admin)){Err(stream,403,"Dirección no permitida.");return false;}bool authorized=admin||Authorized(Get(h,"Cookie"));
   if(method=="GET"){
    if(path=="/"){Send(stream,200,"text/html; charset=utf-8",html);return false;}
    if(path=="/brand.png"){Send(stream,200,"image/png",brandPng);return false;}
    if(path=="/api/session"){Reply(stream,200,new{ok=true,admin=admin,authorized=authorized,version="1.5.0",device=Environment.MachineName});return false;}
    if(!authorized){Err(stream,401,"Vincula el dispositivo primero.");return false;}
    if(path=="/api/display/info"){try{Reply(stream,200,new{ok=true,status=display.GetStatus(admin)});}catch{Err(stream,500,"No se pudieron detectar las pantallas.");}return false;}
    if(path=="/api/state"){lock(sync){var profiles=cfg.profiles.Select(p=>new{id=p.id,name=p.name,submenu=p.submenu,spotify=p.spotify,buttons=p.buttons.Select(b=>new{id=b.id,label=b.label,icon=b.icon,color=b.color,action=b.action,menu=b.menu,image=b.image}).ToArray()}).ToArray();Reply(stream,200,new{ok=true,profiles=profiles,metrics=metrics.Snapshot(),battery=batteries.Snapshot(),networks=admin?Connections():null});}return false;}
    if(path=="/api/spotify"||path=="/api/spotify/lyrics-clock"){Reply(stream,200,new{ok=true,track=SpotifyNowPlaying.Get(path.EndsWith("/lyrics-clock",StringComparison.Ordinal))});return false;}
    if(path=="/api/lyrics"){
     var track=SpotifyNowPlaying.CurrentForCover();
     var lyric=LicensedLyrics.Get(track==null?null:SpotifyNowPlaying.CurrentPosition(track,DateTime.UtcNow));
     Reply(stream,200,new{ok=true,title=track==null?"":track.title,artist=track==null?"":track.artist,album=track==null?"":track.album??"",lines=lyric.lines,source=lyric.source,status=lyric.status,notice=lyric.notice});
     return false;
    }
    if(path=="/api/admin/lyrics-provider"&&admin){Reply(stream,200,new{ok=true,configured=LicensedLyrics.Configured()});return false;}
    if(path.StartsWith("/api/icon/",StringComparison.Ordinal)){byte[] icon;lock(sync)icons.TryGetValue(path.Substring(10),out icon);if(icon==null){Err(stream,404,"Icono no disponible.");return false;}Send(stream,200,"image/png",icon);return false;}
    if(path=="/api/admin/catalog"&&admin){Reply(stream,200,new{ok=true,apps=AppIcons.Catalog()});return false;}
    if(path=="/api/admin"&&admin){lock(sync)Reply(stream,200,new{ok=true,pin=cfg.pin,addresses=Addresses(),networks=Connections(),profiles=cfg.profiles});return false;}
    Err(stream,404,"No encontrado.");return false;
   }
   if(method!="POST"||Get(h,"X-EchoDesk")!="1"||!Get(h,"Content-Type").StartsWith("application/json",StringComparison.OrdinalIgnoreCase)||h.ContainsKey("Transfer-Encoding")){Err(stream,403,"Solicitud no permitida.");return false;}
   string origin=Get(h,"Origin");if(origin!=""&&origin!="http://"+host){Err(stream,403,"Origen no permitido.");return false;}
   int length;if(!Int32.TryParse(Get(h,"Content-Length"),out length)||length<2||length>1048576){Err(stream,400,"Tamaño inválido.");return false;}
   Dictionary<string,object> body;try{string raw=Encoding.UTF8.GetString(ReadBody(stream,length));lock(sync)body=json.Deserialize<Dictionary<string,object>>(raw);if(body==null)throw new Exception();}catch{Err(stream,400,"Datos inválidos.");return false;}
   if(path=="/api/pair"){if(admin){Reply(stream,200,new{ok=true});return false;}lock(sync){string key=ip.ToString();DateTime now=DateTime.UtcNow;foreach(var old in attempts.Keys.ToArray()){attempts[old].RemoveAll(x=>x<now.AddMinutes(-5));if(attempts[old].Count==0)attempts.Remove(old);}while(globalAttempts.Count>0&&globalAttempts.Peek()<now.AddMinutes(-5))globalAttempts.Dequeue();List<DateTime> list;if(!attempts.TryGetValue(key,out list))attempts[key]=list=new List<DateTime>();if(list.Count>=6||globalAttempts.Count>=24){Err(stream,429,"Demasiados intentos. Espera cinco minutos.");return false;}list.Add(now);globalAttempts.Enqueue(now);if(!Constant(Str(body,"pin"),cfg.pin)){Err(stream,401,"PIN incorrecto.");return false;}attempts.Remove(key);Reply(stream,200,new{ok=true},"ed_session="+Token()+"; Path=/; HttpOnly; SameSite=Strict; Max-Age=2592000");return false;}}
   if(!authorized){Err(stream,401,"La vinculación expiró.");return false;}
   if(path.StartsWith("/api/display/",StringComparison.Ordinal)){
    try{
     if(path=="/api/display/enable"){if(!admin){Err(stream,403,"Activa la pantalla desde tu PC.");return false;}
      if(!body.ContainsKey("confirm")||!(body["confirm"] is bool)||!(bool)body["confirm"]){Err(stream,400,"Confirma que deseas compartir esta pantalla.");return false;}
      display.Enable(Str(body,"monitor"),body.ContainsKey("touch")&&body["touch"] is bool&&(bool)body["touch"]);Reply(stream,200,new{ok=true,status=display.GetStatus(true)});return false;}
     if(path=="/api/display/disable"){if(!admin){Err(stream,403,"Detén la pantalla desde tu PC.");return false;}display.Stop();Reply(stream,200,new{ok=true});return false;}
     if(path=="/api/display/start"){var lease=display.Start();Reply(stream,200,new{ok=true,token=lease.token,label=lease.label,touch=lease.touch});return false;}
     if(path=="/api/display/end"){display.End(Str(body,"token"));Reply(stream,200,new{ok=true});return false;}
     if(path=="/api/display/virtual"||path=="/api/display/extend"||path=="/api/display/modes"||path=="/api/display/mode"){
      if(!admin){Err(stream,403,"Configura los monitores desde el PC.");return false;}
      if(path=="/api/display/modes"){Reply(stream,200,new{ok=true,modes=VirtualMonitor.Modes(Str(body,"monitor"))});return false;}
      if(!body.ContainsKey("confirm")||!(body["confirm"] is bool)||!(bool)body["confirm"]){Err(stream,400,"Confirma el cambio en el PC.");return false;}
      display.Stop();
      if(path=="/api/display/virtual"){VirtualMonitor.Create();}
      else if(path=="/api/display/extend"){VirtualMonitor.Extend();}
      else {VirtualMonitor.Apply(Str(body,"monitor"),Str(body,"mode"));}
      Reply(stream,200,new{ok=true,status=display.GetStatus(true)});return false;
     }
     if(path=="/api/display/input"){
      display.Input(Str(body,"token"),Str(body,"action"),Number(body,"x"),Number(body,"y"),IntValue(body,"sequence"));
      Reply(stream,200,new{ok=true});return false;
     }
     if(path=="/api/display/stream"){
      string key=Str(body,"token"),preset=Str(body,"preset");int fps=DisplayShare.Fps(IntValue(body,"fps"));
      DisplayShare.Preset(preset);
      display.BeginStream(key);
      try{
       // HTTP close-delimited binary stream. Each JPEG has a 4-byte little endian length.
       // The socket is bounded and the viewer discards obsolete complete images.
       byte[] header=Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: application/octet-stream\r\nConnection: close\r\nCache-Control: no-store, no-transform\r\nX-Content-Type-Options: nosniff\r\nX-Frame-Options: DENY\r\n\r\n");
       stream.Write(header,0,header.Length);
       while(!disposed){
        byte[] frame;try{frame=display.Frame(key,preset,fps,true);}catch(DisplayShare.ShareError e){if(e.Code==429){Thread.Sleep(15);continue;}throw;}
        if(frame.Length<=0||frame.Length>2097152)break;
        byte[] lengthBytes=BitConverter.GetBytes(frame.Length);
        stream.Write(lengthBytes,0,lengthBytes.Length);stream.Write(frame,0,frame.Length);
       }
      }catch{}finally{display.EndStream(key);}
      return false;
     }
     if(path=="/api/display/frame"){
      // This connection can be reused by the browser, but each request still passes all security checks.
      var frame=display.Frame(Str(body,"token"),Str(body,"preset"),body.ContainsKey("fps")?IntValue(body,"fps"):30,false);
      bool reuse=request[2]=="HTTP/1.1"&&!Get(h,"Connection").Split(',').Any(x=>x.Trim().Equals("close",StringComparison.OrdinalIgnoreCase));
      Send(stream,200,"image/jpeg",frame,null,reuse);return reuse;
     }
     Err(stream,404,"Acción de pantalla no disponible.");
    }catch(DisplayShare.ShareError e){Err(stream,e.Code,e.Message);}catch{Err(stream,500,"No se pudo compartir la pantalla.");}
    return false;
   }
   if(path=="/api/logout"){Reply(stream,200,new{ok=true},"ed_session=; Path=/; HttpOnly; SameSite=Strict; Max-Age=0");return false;}
   if(path=="/api/action"){ButtonDef b;lock(sync)b=cfg.profiles.SelectMany(p=>p.buttons).FirstOrDefault(x=>x.id==Str(body,"id"));if(b==null){Err(stream,404,"Botón no encontrado.");return false;}if((b.action=="shutdown"||b.action=="restart"||b.action=="sleep")&&(!body.ContainsKey("confirm")||!(body["confirm"] is bool)||!(bool)body["confirm"])){Err(stream,400,"Confirma esta acción.");return false;}try{lock(actionSync)Actions.Run(b);Reply(stream,200,new{ok=true,message=b.label+" · enviado"});}catch(Exception e){Err(stream,500,e.Message);}return false;}
   if(!admin){Err(stream,403,"Edita los botones desde tu PC.");return false;}
   if(path=="/api/admin/lyrics-provider"){
    try{
     string mode=Str(body,"mode");
     if(mode=="disable")LicensedLyrics.Configure("",false);
     else if(mode=="enable"){
      if(String.IsNullOrWhiteSpace(Str(body,"key")))throw new InvalidDataException("Introduce tu clave de API.");
      LicensedLyrics.Configure(Str(body,"key"),body.ContainsKey("authorized")&&body["authorized"] is bool&&(bool)body["authorized"]);
     }else throw new InvalidDataException("Acción no válida.");
     Reply(stream,200,new{ok=true,configured=LicensedLyrics.Configured()});
    }catch{Err(stream,400,"No se pudo guardar. Verifica la clave y la autorización.");}
    return false;
   }
   if(path=="/api/admin/lyrics"){
    try{
     var track=SpotifyNowPlaying.CurrentForCover();
     if(track==null||track.title!=Str(body,"title")||track.artist!=Str(body,"artist")||(track.album??"")!=Str(body,"album"))
      throw new Exception("La canción cambió. Vuelve a seleccionar la letra.");
     int count=0;
     if(Str(body,"mode")=="remove")SpotifyLyrics.Remove(track);
     else if(Str(body,"mode")=="import")count=SpotifyLyrics.Save(track,Str(body,"lrc"));
     else throw new Exception("Acción de letra inválida.");
     Reply(stream,200,new{ok=true,count=count});
    }catch(Exception e){Err(stream,400,e.Message);}
    return false;
   }
   if(path=="/api/admin/cover"){
    try{
     var track=SpotifyNowPlaying.CurrentForCover();
     if(track==null||track.title!=Str(body,"title")||track.artist!=Str(body,"artist")||(track.album??"")!=Str(body,"album"))
      throw new Exception("La canción cambió. Vuelve a seleccionar la portada.");
     if(Str(body,"mode")=="remove")SpotifyArtwork.RemoveLocal(track);
     else if(Str(body,"mode")=="link")SpotifyArtwork.SaveLink(track,Str(body,"link"));
     else if(Str(body,"mode")=="image")SpotifyArtwork.SaveImage(track,Str(body,"image"));
     else throw new Exception("Acción de portada inválida.");
     Reply(stream,200,new{ok=true});
    }catch(Exception e){Err(stream,400,e.Message);}
    return false;
   }
   if(path=="/api/admin/icon"){try{var b=new ButtonDef{action=Str(body,"action"),target=Str(body,"target"),autoIcon=true};byte[] png=AppIcons.ForButton(b);Reply(stream,200,new{ok=true,image=png==null?null:"data:image/png;base64,"+Convert.ToBase64String(png)});}catch{Reply(stream,200,new{ok=true,image=(string)null});}return false;}
   if(path=="/api/admin/browse"){try{string file=AppIcons.PickFile();Reply(stream,200,new{ok=true,path=file});}catch(Exception e){Err(stream,500,e.Message);}return false;}
   if(path=="/api/admin/save"){try{List<Profile> profiles;lock(sync)profiles=json.ConvertToType<List<Profile>>(body["profiles"]);Validate(profiles);NormalizeSpotifyMenus(profiles);Validate(profiles);var newIcons=AppIcons.Build(profiles);lock(sync){var replacement=new Settings{schema=4,pin=cfg.pin,secret=cfg.secret,profiles=profiles};Persist(replacement);cfg=replacement;icons=newIcons;}Reply(stream,200,new{ok=true,profiles=profiles});}catch(Exception e){Err(stream,400,e.Message);}return false;}
   if(path=="/api/admin/rotate"){display.Stop();lock(sync){var replacement=new Settings{schema=4,pin=Pin(),secret=RandomHex(32),profiles=cfg.profiles};Persist(replacement);cfg=replacement;attempts.Clear();globalAttempts.Clear();Reply(stream,200,new{ok=true,pin=cfg.pin});}return false;}
   Err(stream,404,"No encontrado.");return false;
  }
  static string Get(Dictionary<string,string> d,string key){string v;return d.TryGetValue(key,out v)?v:"";}
  static string Str(Dictionary<string,object> d,string key){object v;return d.TryGetValue(key,out v)&&v!=null?Convert.ToString(v):"";}
  static string RandomHex(int n){byte[] b=new byte[n];using(var rng=RandomNumberGenerator.Create())rng.GetBytes(b);return BitConverter.ToString(b).Replace("-","").ToLowerInvariant();}
  static string Pin(){byte[] b=new byte[4];using(var rng=RandomNumberGenerator.Create())rng.GetBytes(b);return (BitConverter.ToUInt32(b,0)%1000000).ToString("D6");}
  static bool Constant(string a,string b){if(a==null||b==null||a.Length!=b.Length)return false;int v=0;for(int i=0;i<a.Length;i++)v|=a[i]^b[i];return v==0;}
  string Sign(string payload){using(var h=new HMACSHA256(Encoding.UTF8.GetBytes(cfg.secret)))return BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(payload))).Replace("-","").ToLowerInvariant();}
  string Token(){string p=DateTime.UtcNow.AddDays(30).Ticks.ToString()+"."+RandomHex(16);return p+"."+Sign(p);}
  bool Authorized(string cookies){lock(sync){foreach(string c in cookies.Split(';')){string p=c.Trim();if(!p.StartsWith("ed_session="))continue;string[] a=p.Substring(11).Split('.');long ticks;if(a.Length!=3||!Int64.TryParse(a[0],out ticks)||ticks<DateTime.UtcNow.Ticks||ticks>DateTime.UtcNow.AddDays(31).Ticks)continue;if(Constant(a[2],Sign(a[0]+"."+a[1])))return true;}return false;}}
  void Load(){lock(sync){string p=Path.Combine(Dir,"settings.json");if(File.Exists(p)){try{cfg=json.Deserialize<Settings>(File.ReadAllText(p));if(cfg==null||cfg.pin==null||cfg.pin.Length!=6||String.IsNullOrEmpty(cfg.secret))throw new Exception();if(cfg.schema<4){if(cfg.schema<2)AddApplicationMenus(cfg.profiles);Validate(cfg.profiles);if(cfg.schema<3)UpgradeMenus(cfg.profiles);NormalizeSpotifyMenus(cfg.profiles);cfg.schema=4;Validate(cfg.profiles);File.Copy(p,p+".before-1.1.7",true);Persist(cfg);}else Validate(cfg.profiles);return;}catch{File.Copy(p,p+".invalid-"+DateTime.Now.ToString("yyyyMMddHHmmss"),true);}}cfg=new Settings{schema=4,pin=Pin(),secret=RandomHex(32),profiles=Defaults()};AddApplicationMenus(cfg.profiles);UpgradeMenus(cfg.profiles);NormalizeSpotifyMenus(cfg.profiles);Persist(cfg);}}
  void Persist(Settings s){string p=Path.Combine(Dir,"settings.json"),t=p+".tmp";File.WriteAllText(t,json.Serialize(s),new UTF8Encoding(false));if(File.Exists(p))File.Replace(t,p,null);else File.Move(t,p);}
  static void Validate(List<Profile> profiles){if(profiles==null||profiles.Count<1||profiles.Count>24)throw new Exception("Crea entre 1 y 24 perfiles.");var ids=new HashSet<string>();foreach(var p in profiles){if(p==null||String.IsNullOrWhiteSpace(p.id)||p.id.Length>64||!ids.Add(p.id)||String.IsNullOrWhiteSpace(p.name)||p.name.Length>24||p.buttons==null||p.buttons.Count>24)throw new Exception("Perfil inválido (máximo 24 botones).");foreach(var b in p.buttons){if(b==null||String.IsNullOrWhiteSpace(b.id)||b.id.Length>64||!ids.Add(b.id)||String.IsNullOrWhiteSpace(b.label)||b.label.Length>28||String.IsNullOrWhiteSpace(b.icon)||b.icon.Length>12||!Actions.Colors.Contains(b.color)||!Actions.Types.Contains(b.action)||(b.target??"").Length>1024||(b.args??"").Length>1024)throw new Exception("Hay un botón inválido.");if(new[]{"launch","hotkey","url","command","appfolder"}.Contains(b.action)&&String.IsNullOrWhiteSpace(b.target))throw new Exception("Falta el destino de "+b.label);if(b.action=="url"){Uri u;if(!Uri.TryCreate(b.target,UriKind.Absolute,out u)||(u.Scheme!="https"&&u.Scheme!="http"))throw new Exception("La URL debe comenzar por http:// o https://");}if(b.action=="hotkey")Actions.ParseKeys(b.target);if(b.action=="appfolder"&&!AppIcons.ValidAppId(b.target))throw new Exception("Aplicación de Windows inválida.");if(!String.IsNullOrEmpty(b.menu)&&!profiles.Any(x=>x!=null&&x.submenu&&x.id==b.menu&&x.id!=p.id))throw new Exception("El submenú de "+b.label+" no existe o es inválido.");if(b.action=="menu"&&String.IsNullOrEmpty(b.menu))throw new Exception("Selecciona un submenú para "+b.label);}}if(!profiles.Any(p=>!p.submenu))throw new Exception("Debe existir al menos un perfil principal.");}
  static ButtonDef B(string label,string icon,string color,string action,string target="",string args=""){return new ButtonDef{id=Guid.NewGuid().ToString("N"),label=label,icon=icon,color=color,action=action,target=target,args=args};}
  static Profile P(string name,params ButtonDef[] b){return new Profile{id=Guid.NewGuid().ToString("N"),name=name,buttons=b.ToList()};}
  static void AddApplicationMenus(List<Profile> profiles) {
   if (profiles == null) return;
   var mainProfiles = profiles.ToList();
   foreach (string kind in new[] { "spotify", "discord" }) {
    var launchers = mainProfiles
     .Where(mainProfile => mainProfile != null && mainProfile.buttons != null)
     .SelectMany(mainProfile => mainProfile.buttons)
     .Where(launcher => launcher != null && launcher.action == kind && String.IsNullOrEmpty(launcher.menu))
     .ToList();
    if (launchers.Count == 0 || profiles.Count >= 24) continue;
    Profile submenuProfile = kind == "spotify"
     ? P("Spotify",
        B("Anterior", "◀", "green", "spotify_prev"),
        B("Play / pausa", "▶", "green", "spotify_play"),
        B("Siguiente", "▶|", "green", "spotify_next"),
        B("Volumen +", "＋", "cyan", "volup"),
        B("Volumen −", "−", "cyan", "voldown"))
     : P("Discord",
        B("Mute / unmute", "●", "rose", "discord_mute"),
        B("Ensordecer", "◉", "violet", "discord_deafen"),
        B("Volumen +", "＋", "cyan", "volup"),
        B("Volumen −", "−", "cyan", "voldown"));
    submenuProfile.submenu = true;
    submenuProfile.spotify = kind == "spotify";
    profiles.Add(submenuProfile);
    foreach (var launcherButton in launchers) launcherButton.menu = submenuProfile.id;
   }
  }
  internal static void UpgradeMenus(List<Profile> profiles) {
   var links = profiles.SelectMany(profile => profile.buttons)
    .Where(button => !String.IsNullOrEmpty(button.menu) && Actions.IsLauncher(button.action)).ToList();
   foreach (var link in links) {
    var submenu = profiles.FirstOrDefault(profile => profile.submenu && profile.id == link.menu);
    if (submenu == null) continue;
    bool spotify = IsSpotifyLauncher(link);
    if (spotify) {
     submenu.spotify=true;
     foreach (var control in submenu.buttons) {
      if (control.action == "play") control.action = "spotify_play";
      else if (control.action == "next") control.action = "spotify_next";
      else if (control.action == "prev") control.action = "spotify_prev";
      else if (control.action == "volup" && control.label == "Volumen +") control.label = "Volumen PC +";
      else if (control.action == "voldown" && control.label == "Volumen −") control.label = "Volumen PC −";
     }
    }
    if (spotify) continue;
    if (submenu.buttons.Count < 24 && !submenu.buttons.Any(button => String.IsNullOrEmpty(button.menu) &&
        button.action == link.action && (button.target ?? "") == (link.target ?? "") && (button.args ?? "") == (link.args ?? ""))) {
     var open = B(("Abrir " + link.label).Substring(0, Math.Min(28, 6 + link.label.Length)),
       link.icon, link.color, link.action, link.target ?? "", link.args ?? "");
     open.autoIcon = link.autoIcon;
     submenu.buttons.Add(open);
    }
   }
  }
  internal static bool IsSpotifyLauncher(ButtonDef button){
   if(button.action=="spotify")return true;
   if(button.action!="launch"&&button.action!="appfolder"&&button.action!="url"&&button.action!="command")return false;
   string label=button.label??"",target=button.target??"";
   return String.Equals(label,"Spotify",StringComparison.OrdinalIgnoreCase)||
    String.Equals(label,"Abrir Spotify",StringComparison.OrdinalIgnoreCase)||
    target.IndexOf("Spotify.exe",StringComparison.OrdinalIgnoreCase)>=0||
    target.IndexOf("SpotifyAB.SpotifyMusic_",StringComparison.OrdinalIgnoreCase)>=0||
    target.IndexOf("Spotify.lnk",StringComparison.OrdinalIgnoreCase)>=0||
    String.Equals(target,"spotify:",StringComparison.OrdinalIgnoreCase)||
    String.Equals(target.TrimEnd('/'),"https://open.spotify.com",StringComparison.OrdinalIgnoreCase);
  }
  internal static void NormalizeSpotifyMenus(List<Profile> profiles){
   var linked=new HashSet<string>(profiles.SelectMany(p=>p.buttons)
     .Where(b=>!String.IsNullOrEmpty(b.menu)&&IsSpotifyLauncher(b)).Select(b=>b.menu));
   foreach(var profile in profiles){
    if(!profile.submenu){profile.spotify=false;continue;}
    if(profile.spotify||linked.Contains(profile.id)||String.Equals(profile.name,"Spotify",StringComparison.OrdinalIgnoreCase)||
       profile.buttons.Any(b=>b.action=="spotify_play"||b.action=="spotify_next"||b.action=="spotify_prev")){
     profile.spotify=true;
     // Remove only these Spotify controls inside its submenu. Other
     // application launchers, custom buttons and the main Spotify tile stay.
     profile.buttons.RemoveAll(b=>b.action=="spotify_shuffle"||b.action=="spotify_repeat"||
      (String.IsNullOrEmpty(b.menu)&&String.IsNullOrEmpty(b.args)&&IsSpotifyLauncher(b)));
     foreach(var b in profile.buttons){
      if(b.action=="play")b.action="spotify_play";
      else if(b.action=="next")b.action="spotify_next";
      else if(b.action=="prev")b.action="spotify_prev";
     }
    }
   }
  }
  static List<Profile> Defaults(){return new List<Profile>{P("Inicio",B("Spotify","♫","green","spotify"),B("Discord","◉","violet","discord"),B("Steam","◈","blue","steam"),B("Fortnite","F","purple","fortnite"),B("Volumen +","＋","cyan","volup"),B("Volumen −","−","cyan","voldown"),B("Silencio","♪","amber","mute"),B("Play / pausa","▶","green","play")),P("Audio",B("Anterior","◀","blue","prev"),B("Play / pausa","▶","green","play"),B("Siguiente","▶|","blue","next"),B("Micrófono","●","rose","mic"),B("Volumen +","＋","cyan","volup"),B("Volumen −","−","cyan","voldown"),B("Silencio","♪","amber","mute")),P("Streaming",B("Abrir OBS","OBS","violet","obs"),B("Escena 1","1","blue","hotkey","Ctrl+Shift+F1"),B("Escena 2","2","blue","hotkey","Ctrl+Shift+F2"),B("Escena 3","3","blue","hotkey","Ctrl+Shift+F3"),B("Micrófono","●","rose","mic")),P("Sistema",B("Explorador","▣","blue","explorer"),B("Administrador","▥","cyan","taskmgr"),B("Bloquear","▦","violet","lock"),B("Suspender","☾","amber","sleep"),B("Reiniciar","↻","amber","restart"),B("Apagar","⏻","rose","shutdown"),B("Cancelar apagado","×","green","cancelshutdown"))};}
 }
 public class DetectedApp { public string name {get;set;} public string action {get;set;} public string target {get;set;} public string template {get;set;} }
 static class AppIcons {
  const string FolderPrefix="shell:AppsFolder\\";
  [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] struct SHFILEINFO { public IntPtr hIcon;public int iIcon;public uint dwAttributes;[MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)]public string szDisplayName;[MarshalAs(UnmanagedType.ByValTStr,SizeConst=80)]public string szTypeName; }
  [DllImport("shell32.dll",CharSet=CharSet.Unicode,EntryPoint="SHGetFileInfoW")] static extern IntPtr ShellInfo(string path,uint attrs,out SHFILEINFO info,uint cb,uint flags);
  [DllImport("shell32.dll",CharSet=CharSet.Unicode,EntryPoint="SHGetFileInfoW")] static extern IntPtr ShellInfoPidl(IntPtr pidl,uint attrs,out SHFILEINFO info,uint cb,uint flags);
  [DllImport("shell32.dll",CharSet=CharSet.Unicode)] static extern int SHParseDisplayName(string name,IntPtr binding,out IntPtr pidl,uint mask,out uint attrs);
  [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);
  static T Sta<T>(Func<T> f){if(Thread.CurrentThread.GetApartmentState()==ApartmentState.STA)return f();T result=default(T);Exception failure=null;var t=new Thread(()=>{try{result=f();}catch(Exception ex){failure=ex;}});t.IsBackground=true;t.SetApartmentState(ApartmentState.STA);t.Start();t.Join();if(failure!=null)throw failure;return result;}
  public static bool ValidAppId(string id){if(String.IsNullOrEmpty(id)||!id.StartsWith(FolderPrefix,StringComparison.OrdinalIgnoreCase)||id.Length>1024)return false;string s=id.Substring(FolderPrefix.Length);return s.Length>0&&s.All(c=>Char.IsLetterOrDigit(c)||"._!{}-".IndexOf(c)>=0);}
  static string Template(string name,string path){string s=(name+" "+path).ToLowerInvariant();if(s.Contains("spotify"))return "spotify";if(s.Contains("discord"))return "discord";if(s.Contains("obs studio")||s.Contains("obs-studio")||s.Contains("obs64.exe"))return "obs";if(s.Contains("steam"))return "steam";if(s.Contains("fortnite"))return "fortnite";return "custom";}
  static List<DetectedApp> Shortcuts(){var apps=new List<DetectedApp>();var roots=new[]{Environment.GetFolderPath(Environment.SpecialFolder.Programs),Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)};foreach(var root in roots.Distinct()){if(String.IsNullOrEmpty(root)||!Directory.Exists(root))continue;try{bool desktop=root==roots[2]||root==roots[3];foreach(var path in Directory.EnumerateFiles(root,"*.*",desktop?SearchOption.TopDirectoryOnly:SearchOption.AllDirectories)){string ext=Path.GetExtension(path).ToLowerInvariant();if(ext!=".lnk"&&ext!=".url")continue;string name=Path.GetFileNameWithoutExtension(path);if(name.Length==0||name.Length>120||name.IndexOf("uninstall",StringComparison.OrdinalIgnoreCase)>=0||name.IndexOf("desinstalar",StringComparison.OrdinalIgnoreCase)>=0)continue;apps.Add(new DetectedApp{name=name,action="launch",target=path,template=Template(name,path)});if(apps.Count>=400)break;}}catch{}if(apps.Count>=400)break;}return apps;}
  public static List<DetectedApp> Catalog(){var list=Shortcuts();try{using(var p=new Process()){p.StartInfo=new ProcessStartInfo("powershell.exe","-NoLogo -NoProfile -NonInteractive -Command \"[Console]::OutputEncoding=[Text.Encoding]::UTF8; ConvertTo-Json -InputObject @(Get-StartApps | Select-Object Name,AppID) -Compress\""){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,StandardOutputEncoding=Encoding.UTF8};p.Start();var task=p.StandardOutput.ReadToEndAsync();if(p.WaitForExit(7000)&&task.Wait(1000)){var serializer=new JavaScriptSerializer{MaxJsonLength=400000};var rows=serializer.Deserialize<List<Dictionary<string,object>>>(task.Result);if(rows!=null)foreach(var row in rows){if(!row.ContainsKey("Name")||!row.ContainsKey("AppID"))continue;string name=Convert.ToString(row["Name"]),target=FolderPrefix+Convert.ToString(row["AppID"]);if(String.IsNullOrWhiteSpace(name)||name.Length>120||!ValidAppId(target))continue;list.Add(new DetectedApp{name=name,action="appfolder",target=target,template=Template(name,target)});if(list.Count>=600)break;}}else try{p.Kill();}catch{}}}catch{}return list.GroupBy(a=>a.name,StringComparer.CurrentCultureIgnoreCase).Select(g=>g.First()).OrderBy(a=>a.name,StringComparer.CurrentCultureIgnoreCase).Take(400).ToList();}
  static string Resolve(ButtonDef b,List<DetectedApp> shortcuts){if(b.autoIcon==false)return null;string action=b.action??"";if(action=="launch"||action=="command"||action=="appfolder"){string p=Environment.ExpandEnvironmentVariables(b.target??"");if(ValidAppId(p))return p;if(!Path.IsPathRooted(p)||p.StartsWith("\\\\"))return null;return File.Exists(p)?p:null;}
   string pf=Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),pf86=Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),roam=Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);var candidates=new List<string>();switch(action){case "spotify":candidates.Add(Path.Combine(roam,"Spotify","Spotify.exe"));candidates.Add(Path.Combine(local,"Spotify","Spotify.exe"));break;case "discord":try{string d=Path.Combine(local,"Discord");if(Directory.Exists(d))foreach(string sub in Directory.GetDirectories(d,"app-*",SearchOption.TopDirectoryOnly).OrderByDescending(x=>x)){candidates.Add(Path.Combine(sub,"Discord.exe"));}}catch{}break;case "steam":candidates.Add(Path.Combine(pf86,"Steam","steam.exe"));break;case "fortnite":candidates.Add(Path.Combine(pf,"Epic Games","Fortnite","FortniteGame","Binaries","Win64","FortniteClient-Win64-Shipping.exe"));break;case "obs":candidates.Add(Path.Combine(pf,"obs-studio","bin","64bit","obs64.exe"));break;case "explorer":candidates.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"));break;case "taskmgr":candidates.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),"taskmgr.exe"));break;default:return null;}
   string file=candidates.FirstOrDefault(File.Exists);if(file!=null)return file;var link=shortcuts.FirstOrDefault(x=>x.template==action);return link==null?null:link.target;}
  static byte[] Extract(string path){if(String.IsNullOrEmpty(path))return null;SHFILEINFO info=new SHFILEINFO();IntPtr pidl=IntPtr.Zero;try{uint cb=(uint)Marshal.SizeOf(typeof(SHFILEINFO));IntPtr result;if(ValidAppId(path)){uint attrs;if(SHParseDisplayName(path,IntPtr.Zero,out pidl,0,out attrs)!=0||pidl==IntPtr.Zero)return null;result=ShellInfoPidl(pidl,0,out info,cb,0x100|0x8);}else result=ShellInfo(path,0,out info,cb,0x100);if(result==IntPtr.Zero||info.hIcon==IntPtr.Zero)return null;using(var icon=(Icon)Icon.FromHandle(info.hIcon).Clone())using(var bmp=icon.ToBitmap())using(var m=new MemoryStream()){bmp.Save(m,System.Drawing.Imaging.ImageFormat.Png);return m.ToArray();}}catch{return null;}finally{if(info.hIcon!=IntPtr.Zero)DestroyIcon(info.hIcon);if(pidl!=IntPtr.Zero)Marshal.FreeCoTaskMem(pidl);}}
  public static byte[] ForButton(ButtonDef b){return Sta(()=>{try{return Extract(Resolve(b,Shortcuts()));}catch{return null;}});}
  public static Dictionary<string,byte[]> Build(List<Profile> profiles){return Sta(()=>{var map=new Dictionary<string,byte[]>();var cache=new Dictionary<string,byte[]>(StringComparer.OrdinalIgnoreCase);var shortcuts=Shortcuts();foreach(var b in profiles.SelectMany(p=>p.buttons)){b.image=null;try{string path=Resolve(b,shortcuts);if(String.IsNullOrEmpty(path))continue;byte[] png;if(!cache.TryGetValue(path,out png)){png=Extract(path);cache[path]=png;}if(png==null||png.Length==0)continue;string key;using(var sha=SHA256.Create())key=BitConverter.ToString(sha.ComputeHash(png)).Replace("-","").ToLowerInvariant();map[key]=png;b.image="/api/icon/"+key;}catch{}}return map;});}
  public static string PickFile(){return Sta(()=>{using(var owner=new Form{TopMost=true,ShowInTaskbar=false,Opacity=0,Width=1,Height=1,StartPosition=FormStartPosition.CenterScreen})using(var dialog=new OpenFileDialog{Title="Elige un acceso directo o aplicación",Filter="Aplicaciones y accesos directos (*.exe;*.lnk;*.url)|*.exe;*.lnk;*.url|Todos los archivos (*.*)|*.*",InitialDirectory=Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),CheckFileExists=true,DereferenceLinks=false,Multiselect=false}){owner.Show();owner.Activate();return dialog.ShowDialog(owner)==DialogResult.OK?dialog.FileName:null;}});}
 }
 static class Actions {
  public static readonly string[] Colors={"blue","cyan","green","violet","purple","amber","rose","slate"};
  public static readonly string[] Types={"spotify","discord","steam","fortnite","obs","volup","voldown","mute","play","next","prev","mic","explorer","taskmgr","lock","sleep","restart","shutdown","cancelshutdown","hotkey","launch","url","command","appfolder","menu","spotify_play","spotify_next","spotify_prev","spotify_shuffle","spotify_repeat","discord_mute","discord_deafen"};
  [DllImport("user32.dll")] static extern void keybd_event(byte key,byte scan,uint flags,UIntPtr extra);
  [DllImport("user32.dll")] static extern bool LockWorkStation();
  static bool DiscordRunning(){foreach(string name in new[]{"Discord","DiscordCanary","DiscordPTB"}){var ps=Process.GetProcessesByName(name);bool found=ps.Length>0;foreach(var p in ps)p.Dispose();if(found)return true;}return false;}
  static void Key(byte v){keybd_event(v,0,0,UIntPtr.Zero);keybd_event(v,0,2,UIntPtr.Zero);}
  static void Open(string target,string args="",string cwd=null){var psi=new ProcessStartInfo(Environment.ExpandEnvironmentVariables(target),Environment.ExpandEnvironmentVariables(args??"")){UseShellExecute=true};if(!String.IsNullOrEmpty(cwd))psi.WorkingDirectory=cwd;Process.Start(psi);}
  static void UriOrWeb(string uri,string fallback){try{Open(uri);}catch{Open(fallback);}}
  static string PF(string sub){return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),sub);}
  internal struct HotkeyKey {
   internal readonly byte VirtualKey,ScanCode;
   internal readonly bool Extended;
   internal HotkeyKey(byte vk,byte scan=0,bool extended=false){VirtualKey=vk;ScanCode=scan;Extended=extended;}
   internal int Identity {get{return VirtualKey|(Extended?0x100:0);}}
  }
  // INPUT must include the largest union member (MOUSEINPUT) to have the
  // correct native size on both x86 and x64, even for keyboard-only events.
  [StructLayout(LayoutKind.Sequential)] struct KeyboardInput {public ushort vk,scan;public uint flags,time;public UIntPtr extra;}
  [StructLayout(LayoutKind.Sequential)] struct MouseInput {public int dx,dy;public uint data,flags,time;public UIntPtr extra;}
  [StructLayout(LayoutKind.Sequential)] struct HardwareInput {public uint message;public ushort low,high;}
  [StructLayout(LayoutKind.Explicit)] struct InputUnion {
   [FieldOffset(0)] public KeyboardInput keyboard;
   [FieldOffset(0)] public MouseInput mouse;
   [FieldOffset(0)] public HardwareInput hardware;
  }
  [StructLayout(LayoutKind.Sequential)] struct NativeInput {public uint type;public InputUnion input;}
  [DllImport("user32.dll",SetLastError=true)] static extern uint SendInput(uint count,NativeInput[] inputs,int size);
  [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code,uint mapType);
  static readonly byte[] NumpadScans={0x52,0x4F,0x50,0x51,0x4B,0x4C,0x4D,0x47,0x48,0x49};
  static HotkeyKey ParseKey(string raw){
   string k=raw.Trim().ToUpperInvariant().Replace(" ","").Replace("_","");
   // Preserve ordinary digits (0x30–0x39). Numpad0–9 are separate
   // Windows virtual keys 0x60–0x69, with their physical scan codes.
   foreach(string prefix in new[]{"NUMPAD","KEYPAD","NUM","KP"}){
    if(k.StartsWith(prefix)&&k.Length==prefix.Length+1&&k[prefix.Length]>='0'&&k[prefix.Length]<='9'){
     int i=k[prefix.Length]-'0';return new HotkeyKey((byte)(0x60+i),NumpadScans[i]);
    }
   }
   switch(k){
    case "NUMPADADD":case "NUMPADPLUS":case "ADD":return new HotkeyKey(0x6B,0x4E);
    case "NUMPADSUBTRACT":case "NUMPADMINUS":case "NUMPAD-":case "SUBTRACT":return new HotkeyKey(0x6D,0x4A);
    case "NUMPADMULTIPLY":case "NUMPAD*":case "MULTIPLY":return new HotkeyKey(0x6A,0x37);
    case "NUMPADDIVIDE":case "NUMPAD/":case "DIVIDE":return new HotkeyKey(0x6F,0x35,true);
    case "NUMPADDECIMAL":case "NUMPADCOMMA":case "NUMPAD.":case "NUMPAD,":case "DECIMAL":return new HotkeyKey(0x6E,0x53);
    case "NUMPADENTER":case "KPENTER":case "KEYPADENTER":return new HotkeyKey(0x0D,0x1C,true);
    case "NUMLOCK":return new HotkeyKey(0x90,0x45,true);
    case "CTRL":case "CONTROL":return new HotkeyKey(0x11);
    case "ALT":return new HotkeyKey(0x12);
    case "SHIFT":return new HotkeyKey(0x10);
    case "WIN":return new HotkeyKey(0x5B,0x5B,true);
    case "SPACE":return new HotkeyKey(0x20);
    case "ENTER":return new HotkeyKey(0x0D,0x1C);
    case "ESC":case "ESCAPE":return new HotkeyKey(0x1B);
    case "TAB":return new HotkeyKey(0x09);
    case "UP":return new HotkeyKey(0x26,0x48,true);
    case "DOWN":return new HotkeyKey(0x28,0x50,true);
    case "LEFT":return new HotkeyKey(0x25,0x4B,true);
    case "RIGHT":return new HotkeyKey(0x27,0x4D,true);
    case "DELETE":return new HotkeyKey(0x2E,0x53,true);
    case "BACKSPACE":return new HotkeyKey(0x08);
   }
   int n;
   if(k.Length==1&&((k[0]>='A'&&k[0]<='Z')||(k[0]>='0'&&k[0]<='9')))return new HotkeyKey((byte)k[0]);
   if(k.StartsWith("F")&&Int32.TryParse(k.Substring(1),out n)&&n>=1&&n<=24)return new HotkeyKey((byte)(0x6F+n));
   throw new Exception("Tecla no admitida: "+raw.Trim()+". Para el teclado numérico usa Numpad0–Numpad9 o NumpadAdd, NumpadSubtract, NumpadMultiply, NumpadDivide, NumpadDecimal, NumpadEnter.");
  }
  internal static List<HotkeyKey> ParseKeys(string target){
   var keys=new List<HotkeyKey>();
   foreach(string raw in (target??"").Split('+')){
    var key=ParseKey(raw);
    if(keys.Any(k=>k.Identity==key.Identity))throw new Exception("Tecla repetida.");
    keys.Add(key);
   }
   if(keys.Count>5||keys.Count==0)throw new Exception("Usa de 1 a 5 teclas.");
   return keys;
  }
  internal static int NativeInputSize(){return Marshal.SizeOf(typeof(NativeInput));}
  static NativeInput KeyboardEvent(HotkeyKey k,bool release){
   uint scan=k.ScanCode==0?MapVirtualKey(k.VirtualKey,0):k.ScanCode;
   return new NativeInput{type=1,input=new InputUnion{keyboard=new KeyboardInput{
    vk=k.VirtualKey,scan=(ushort)scan,flags=(k.Extended?1u:0u)|(release?2u:0u),extra=UIntPtr.Zero}}};
  }
  static void Hotkey(string target){
   var keys=ParseKeys(target);
   var down=keys.Select(k=>KeyboardEvent(k,false)).ToArray();
   int size=NativeInputSize();
   uint pressed=SendInput((uint)down.Length,down,size);
   uint released=0;
   try {if(pressed==(uint)down.Length)Thread.Sleep(70);}
   finally {
    if(pressed>0){
     var up=keys.Take((int)pressed).Reverse().Select(k=>KeyboardEvent(k,true)).ToArray();
     released=SendInput((uint)up.Length,up,size);
     // Retry only key-up events, never the original key-down combination.
     if(released<(uint)up.Length){
      var remaining=up.Skip((int)released).ToArray();
      released+=SendInput((uint)remaining.Length,remaining,size);
     }
    }
   }
   if(pressed!=(uint)down.Length||released!=pressed)throw new InvalidOperationException("Windows no pudo enviar el atajo completo. Comprueba que EchoDesk y la aplicación estén abiertos en la misma sesión y con permisos equivalentes.");
  }
  internal static bool IsLauncher(string action){return new[]{"spotify","discord","steam","fortnite","obs","launch","appfolder","command","url","explorer","taskmgr"}.Contains(action);}
  public static void Run(ButtonDef b){if(!String.IsNullOrEmpty(b.menu))return;switch(b.action){
   case "volup":Key(0xAF);break;case "voldown":Key(0xAE);break;case "mute":Key(0xAD);break;case "play":Key(0xB3);break;case "next":Key(0xB0);break;case "prev":Key(0xB1);break;case "mic":Audio.Toggle();break;
   case "menu":break;
   case "appfolder":if(!AppIcons.ValidAppId(b.target))throw new Exception("Aplicación inválida.");Open("explorer.exe",b.target);break;
   case "spotify_play":case "spotify_next":case "spotify_prev":case "spotify_shuffle":case "spotify_repeat":SpotifyMedia.Run(b.action);break;
   case "discord_mute":if(!DiscordRunning())throw new Exception("Abre la aplicación Discord de escritorio.");Hotkey("Ctrl+Shift+M");break;
   case "discord_deafen":if(!DiscordRunning())throw new Exception("Abre la aplicación Discord de escritorio.");Hotkey("Ctrl+Shift+D");break;
   case "spotify":UriOrWeb("spotify:","https://open.spotify.com/");break;
   case "discord":string d=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Discord","Update.exe");if(File.Exists(d))Open(d,"--processStart Discord.exe");else UriOrWeb("discord:","https://discord.com/app");break;
   case "steam":UriOrWeb("steam://open/main","https://store.steampowered.com/");break;
   case "fortnite":try{Open("com.epicgames.launcher://apps/Fortnite?action=launch&silent=true");}catch{throw new Exception("Instala Epic Games Launcher o edita este botón con el acceso directo de Fortnite.");}break;
   case "obs":string o=PF(@"obs-studio\bin\64bit\obs64.exe");if(!File.Exists(o))throw new Exception("No encontré OBS en su ruta habitual. Edita el botón y elige la ruta de obs64.exe.");Open(o,"",Path.GetDirectoryName(o));break;
   case "explorer":Open("explorer.exe");break;case "taskmgr":Open("taskmgr.exe");break;case "lock":if(!LockWorkStation())throw new Exception("Windows no pudo bloquear la sesión.");break;
   case "sleep":if(!Application.SetSuspendState(PowerState.Suspend,false,false))throw new Exception("Windows no pudo suspenderse.");break;
   case "shutdown":Open("shutdown.exe","/s /t 15 /c \"EchoDesk: apagado solicitado\"");break;case "restart":Open("shutdown.exe","/r /t 15 /c \"EchoDesk: reinicio solicitado\"");break;case "cancelshutdown":Open("shutdown.exe","/a");break;
   case "hotkey":Hotkey(b.target);break;case "url":Open(b.target);break;
   case "launch":case "command":string t=Environment.ExpandEnvironmentVariables(b.target);string cwd=File.Exists(t)?Path.GetDirectoryName(t):null;Open(t,b.args,cwd);break;default:throw new Exception("Acción no compatible.");}}
 }
 sealed class SpotifySessionMissingException : InvalidOperationException {
  internal SpotifySessionMissingException(string message) : base(message) {}
 }
 sealed class SpotifyControlUnavailableException : InvalidOperationException {
  internal SpotifyControlUnavailableException(string message) : base(message) {}
 }
 static class SpotifyMedia {
  internal static bool IsSpotifyId(string appId) {
   if (String.IsNullOrWhiteSpace(appId)) return false;
   appId = appId.Trim();
   if (String.Equals(appId, "Spotify", StringComparison.OrdinalIgnoreCase) ||
       String.Equals(appId, "Spotify.exe", StringComparison.OrdinalIgnoreCase)) return true;
   // Desktop installations can publish an executable path instead of a short AUMID.
   int separator = Math.Max(appId.LastIndexOf('\\'), appId.LastIndexOf('/'));
   if (separator >= 0 && String.Equals(appId.Substring(separator + 1), "Spotify.exe", StringComparison.OrdinalIgnoreCase)) return true;
   const string storeId = "SpotifyAB.SpotifyMusic_zpdnekdrzrea0";
   return String.Equals(appId, storeId, StringComparison.OrdinalIgnoreCase) ||
    appId.StartsWith(storeId + "!", StringComparison.OrdinalIgnoreCase);
  }
  internal static T SelectSession<T>(IEnumerable<T> all, Func<T,string> sourceId) where T : class {
   var sessions = all.Where(candidate => candidate != null).ToList();
   var matches = sessions.Where(candidate => IsSpotifyId(sourceId(candidate))).Take(2).ToList();
   if (matches.Count == 0) {
    if (sessions.Count == 0) throw new SpotifySessionMissingException("Windows no detecta ninguna sesión multimedia. Reproduce Spotify en esta PC (no en otro dispositivo mediante Spotify Connect) y prueba de nuevo.");
    // Report the identifiers, not the track title, so an unfamiliar desktop ID can be diagnosed.
    var ids = sessions.Select(candidate => sourceId(candidate) ?? "(sin identificador)")
      .Select(value => value.Replace('\r', ' ').Replace('\n', ' '))
      .Select(value => value.Length > 110 ? value.Substring(0, 110) + "…" : value)
      .Distinct(StringComparer.OrdinalIgnoreCase).Take(5);
    throw new SpotifySessionMissingException("Windows detecta sesiones, pero ninguna se reconoce como Spotify de escritorio. Identificadores: " + String.Join(" | ", ids) + ". Envía una captura de este mensaje para diagnosticarlo.");
   }
   // Refuse ambiguity rather than target an unrelated player.
   if (matches.Count > 1) throw new InvalidOperationException("Hay más de una sesión de Spotify. Cierra la sesión duplicada.");
   return matches[0];
  }
  internal static T Wait<T>(IAsyncOperation<T> operation) {
   // This code executes on a server worker, never the UI thread. Poll the
   // native WinRT operation directly so no Windows SDK is needed.
   var timer = Stopwatch.StartNew();
   while (operation.Status == AsyncStatus.Started && timer.ElapsedMilliseconds < 2500) Thread.Sleep(20);
   if (operation.Status == AsyncStatus.Started) {
    try { operation.Cancel(); } catch {}
    throw new TimeoutException("Spotify no respondió a tiempo. Comprueba su estado antes de repetir.");
   }
   if (operation.Status == AsyncStatus.Completed) return operation.GetResults();
   if (operation.Status == AsyncStatus.Error) throw new InvalidOperationException("Error de sesión multimedia.", operation.ErrorCode);
   throw new InvalidOperationException("Windows canceló la acción de Spotify.");
  }
  internal static void Run(string action) {
   // Fallback only BEFORE an action is dispatched. Never replay a request
   // that may already have reached Spotify, and never target a browser.
   try { RunSession(action); }
   catch (SpotifySessionMissingException missing) { SpotifyWindow.Run(action, missing.Message); }
   catch (SpotifyControlUnavailableException unavailable) { SpotifyWindow.Run(action, unavailable.Message); }
  }
  static void RunSession(string action) {
   try {
    var manager = Wait(GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
    var media = SelectSession(manager.GetSessions(), candidate => candidate.SourceAppUserModelId);
    var info = media.GetPlaybackInfo();
    var controls = info.Controls;
    bool accepted;
    switch (action) {
     case "spotify_play":
      if (controls.IsPlayPauseToggleEnabled) accepted = Wait(media.TryTogglePlayPauseAsync());
      else if (info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing && controls.IsPauseEnabled) accepted = Wait(media.TryPauseAsync());
      else if (info.PlaybackStatus != GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing && controls.IsPlayEnabled) accepted = Wait(media.TryPlayAsync());
      else throw new SpotifyControlUnavailableException("Spotify no admite play/pausa en esta sesión.");
      break;
     case "spotify_next":
      if (!controls.IsNextEnabled) throw new SpotifyControlUnavailableException("Spotify no permite pasar a la siguiente pista.");
      accepted = Wait(media.TrySkipNextAsync()); break;
     case "spotify_prev":
      if (!controls.IsPreviousEnabled) throw new SpotifyControlUnavailableException("Spotify no permite pasar a la pista anterior.");
      accepted = Wait(media.TrySkipPreviousAsync()); break;
     case "spotify_shuffle":
      if (!controls.IsShuffleEnabled || !info.IsShuffleActive.HasValue) throw new SpotifyControlUnavailableException("Esta sesión de Spotify no permite controlar aleatorio sin enfocar su ventana.");
      accepted = Wait(media.TryChangeShuffleActiveAsync(!info.IsShuffleActive.Value)); break;
     case "spotify_repeat":
      if (!controls.IsRepeatEnabled || !info.AutoRepeatMode.HasValue) throw new SpotifyControlUnavailableException("Esta sesión de Spotify no permite controlar repetir sin enfocar su ventana.");
      var mode = info.AutoRepeatMode.Value;
      var nextMode = mode == MediaPlaybackAutoRepeatMode.None ? MediaPlaybackAutoRepeatMode.List :
         (mode == MediaPlaybackAutoRepeatMode.List ? MediaPlaybackAutoRepeatMode.Track : MediaPlaybackAutoRepeatMode.None);
      accepted = Wait(media.TryChangeAutoRepeatModeAsync(nextMode)); break;
     default: throw new InvalidOperationException("Control de Spotify no admitido.");
    }
    if (!accepted) throw new InvalidOperationException("Spotify rechazó esta acción. No se enviaron teclas multimedia globales.");
   } catch (AggregateException failure) {
    throw new InvalidOperationException("No se pudo controlar la sesión de Spotify: " + failure.GetBaseException().Message);
   }
  }
 }
 public sealed class SpotifyTrack {
  public string title {get;set;}
  public string artist {get;set;}
  public string artwork {get;set;}
  public string album {get;set;}
  public string status {get;set;}
  public string source {get;set;}
  public long? positionMs {get;set;}
  public long? durationMs {get;set;}
  public bool? playing {get;set;}
  public double rate {get;set;}
  public string timelineSource {get;set;}
  internal DateTime SampledUtc;
  internal SpotifyTrack Copy(){return (SpotifyTrack)MemberwiseClone();}
 }
 public sealed class LyricLine {
  public long ms {get;set;}
  public string text {get;set;}
 }
 // Only .lrc files explicitly imported by the PC administrator. No external lyric scraping.
 static class SpotifyLyrics {
  const int Limit=98304,MaxLines=2000;
  const long MaxTime=14400000;
  static readonly object gate=new object();
  static readonly System.Text.RegularExpressions.Regex stamp=new System.Text.RegularExpressions.Regex(@"^\[(\d{1,3}):([0-5]\d)(?:[.:](\d{1,3}))?\]");
  static readonly System.Text.RegularExpressions.Regex offsetTag=new System.Text.RegularExpressions.Regex(@"^\[offset:([+-]?\d{1,6})\]$",System.Text.RegularExpressions.RegexOptions.IgnoreCase);
  static string PathFor(SpotifyTrack t){
   byte[] hash;using(var sha=SHA256.Create())hash=sha.ComputeHash(Encoding.UTF8.GetBytes(SpotifyArtwork.Key(t)));
   return Path.Combine(Server.Dir,"lyrics",BitConverter.ToString(hash).Replace("-","").ToLowerInvariant()+".lrc");
  }
  internal static LyricLine[] Parse(string text){
   if(String.IsNullOrWhiteSpace(text)||Encoding.UTF8.GetByteCount(text)>Limit)throw new InvalidDataException("El archivo LRC debe tener texto y pesar menos de 96 KB.");
   var lines=new List<LyricLine>();
   int offset=0,expandedLength=0;
   foreach(string raw in text.TrimStart('\uFEFF').Replace("\r\n","\n").Replace('\r','\n').Split('\n')){
    string line=raw.Trim();
    var tag=offsetTag.Match(line);
    if(tag.Success){int value;if(Int32.TryParse(tag.Groups[1].Value,out value))offset=Math.Max(-60000,Math.Min(60000,value));continue;}
    var times=new List<long>();
    for(;;){
     var m=stamp.Match(line);if(!m.Success)break;
     int minutes=Int32.Parse(m.Groups[1].Value,CultureInfo.InvariantCulture),seconds=Int32.Parse(m.Groups[2].Value,CultureInfo.InvariantCulture);
     int fraction=m.Groups[3].Success?Int32.Parse(m.Groups[3].Value.PadRight(3,'0'),CultureInfo.InvariantCulture):0;
     long ms=(minutes*60L+seconds)*1000L+fraction;
     if(ms>MaxTime)throw new InvalidDataException("El archivo contiene marcas de tiempo demasiado largas.");
     times.Add(ms);line=line.Substring(m.Length);
     if(times.Count>100)throw new InvalidDataException("Demasiadas marcas de tiempo en una línea.");
    }
    if(times.Count==0)continue;
    string valueText=line.Trim();
    if(valueText.Length>1000)throw new InvalidDataException("Una línea de letra supera los 1000 caracteres.");
    foreach(long time in times){
     if(lines.Count>=MaxLines)throw new InvalidDataException("El archivo supera las 2000 líneas sincronizadas.");
     expandedLength+=valueText.Length;if(expandedLength>200000)throw new InvalidDataException("La letra expandida es demasiado larga.");
     lines.Add(new LyricLine{ms=time,text=valueText});
    }
   }
   if(!lines.Any(l=>!String.IsNullOrWhiteSpace(l.text)))throw new InvalidDataException("No hay versos con tiempos. Importa un archivo LRC sincronizado, no una letra sin marcas.");
   // Apply the signed LRC offset; a positive offset makes lines appear earlier.
   foreach(var l in lines)l.ms=Math.Max(0,Math.Min(MaxTime,l.ms-offset));
   return lines.OrderBy(l=>l.ms).GroupBy(l=>l.ms).Select(g=>new LyricLine{ms=g.Key,text=String.Join("\n",g.Select(l=>l.text).Distinct())}).ToArray();
  }
  internal static int Save(SpotifyTrack track,string lrc){
   var parsed=Parse(lrc);
   lock(gate){
    string path=PathFor(track);Directory.CreateDirectory(Path.GetDirectoryName(path));
    string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
    try{File.WriteAllText(temp,lrc,new UTF8Encoding(false));if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);}
    finally{if(File.Exists(temp))File.Delete(temp);}
   }
   return parsed.Length;
  }
  internal static LyricLine[] Load(SpotifyTrack track){
   if(track==null)return new LyricLine[0];
   lock(gate){try{
    var f=new FileInfo(PathFor(track));
    return f.Exists&&f.Length<=Limit?Parse(File.ReadAllText(f.FullName,Encoding.UTF8)):new LyricLine[0];
   }catch{return new LyricLine[0];}}
  }
  internal static void Remove(SpotifyTrack track){lock(gate){string path=PathFor(track);if(File.Exists(path))File.Delete(path);}}
 }
 // Explicitly enabled, licensed official API. No scraping, bundled API key,
 // lyrics downloading before the owner opts in, or persistent provider lyrics cache.
 public sealed class LyricsResult {
  public LyricLine[] lines {get;set;}
  public string source {get;set;}
  public string status {get;set;}
  public string notice {get;set;}
 }
 static class LicensedLyrics {
  static readonly object gate=new object();
  static readonly string keyPath=Path.Combine(Server.Dir,"lyrics-provider.key");
  static string key;
  static bool initialized,working;
  static int generation;
  static string active="";
  static LyricsResult cached;
  static DateTime expires=DateTime.MinValue,nextRequest=DateTime.MinValue,lastAsked=DateTime.MinValue;
  internal static LyricsResult Empty(string status){return new LyricsResult{lines=new LyricLine[0],source="",status=status,notice=""};}
  static void Initialize(){
   if(initialized)return;initialized=true;
   try{if(File.Exists(keyPath)&&new FileInfo(keyPath).Length<=16384)key=Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(keyPath),null,DataProtectionScope.CurrentUser));}
   catch{key=null;}
  }
  internal static bool Configured(){lock(gate){Initialize();return !String.IsNullOrEmpty(key);}}
  internal static void Configure(string value,bool authorized){
   lock(gate){
    Initialize();
    value=(value??"").Trim();
    if(value.Length>0&&(!authorized||value.Length>256||!System.Text.RegularExpressions.Regex.IsMatch(value,@"^[A-Za-z0-9._-]+$")))
     throw new InvalidDataException("Introduce una clave de API válida y confirma la autorización.");
    if(value.Length==0){if(File.Exists(keyPath))File.Delete(keyPath);key=null;}
    else{
     Directory.CreateDirectory(Server.Dir);string temp=keyPath+"."+Guid.NewGuid().ToString("N")+".tmp";
     try{File.WriteAllBytes(temp,ProtectedData.Protect(Encoding.UTF8.GetBytes(value),null,DataProtectionScope.CurrentUser));if(File.Exists(keyPath))File.Replace(temp,keyPath,null);else File.Move(temp,keyPath);}
     finally{if(File.Exists(temp))File.Delete(temp);}
     key=value;
    }
    generation++;active="";cached=null;expires=DateTime.MinValue;nextRequest=DateTime.MinValue;
   }
  }
  internal static LyricsResult Get(SpotifyTrack t){
   if(t==null||String.IsNullOrEmpty(t.title)||String.IsNullOrEmpty(t.artist))return Empty("Reproduce una canción en Spotify.");
   var local=SpotifyLyrics.Load(t);
   if(local.Length>0)return new LyricsResult{lines=local,source="local",status="Biblioteca local",notice=""};
   lock(gate){
    Initialize();
    if(String.IsNullOrEmpty(key))return Empty("Activa la búsqueda automática en el configurador de tu PC o importa un LRC.");
    if(String.IsNullOrWhiteSpace(t.album)&&!t.durationMs.HasValue)return Empty("Falta el álbum o la duración para identificar la edición; puedes importar un LRC.");
    string id=SpotifyArtwork.Key(t);var now=DateTime.UtcNow;
    if(active!=id||(now-lastAsked).TotalSeconds>45){generation++;active=id;cached=null;expires=DateTime.MinValue;}
    lastAsked=now;
    if(cached!=null&&now<expires)return cached;
    if(!working&&now>=nextRequest){
     int request=generation;string apiKey=key;var track=t.Copy();
     working=true;nextRequest=now.AddSeconds(3);
     ThreadPool.QueueUserWorkItem(_=>{
      LyricsResult answer;int retry=60;
      try{answer=Find(track,apiKey,Request);retry=answer.lines.Length>0?600:60;}
      catch(ProviderException e){answer=Empty(e.Message);retry=e.Wait;}
      catch{answer=Empty("Musixmatch no disponible o respuesta no válida.");retry=60;}
      lock(gate){
       if(request==generation){cached=answer;expires=DateTime.UtcNow.AddSeconds(retry);}
       // Honor rate-limit pauses globally even if the user skips the song.
       nextRequest=key==apiKey?DateTime.UtcNow.AddSeconds(Math.Max(3,retry>=900?retry:3)):DateTime.MinValue;working=false;
      }
     });
    }
    return Empty(now<nextRequest&&!working?"Musixmatch en espera; reintento automático.":"Buscando letra sincronizada…");
   }
  }
  sealed class ProviderException:Exception {
   internal readonly int Wait;
   internal ProviderException(string message,int wait):base(message){Wait=wait;}
  }
  static ProviderException Error(int code){
   if(code==401||code==403)return new ProviderException("Musixmatch: clave sin acceso o licencia insuficiente. Revisa la configuración.",3600);
   if(code==402||code==429)return new ProviderException("Musixmatch: límite de consultas o cuota de API. Se pausó la búsqueda.",900);
   if(code==404)return new ProviderException("Musixmatch: no hay coincidencia sincronizada.",120);
   if(code>=500)return new ProviderException("Musixmatch: servicio temporalmente no disponible.",900);
   return new ProviderException("Musixmatch: solicitud no disponible ("+code+").",120);
  }
  static Dictionary<string,object> Obj(Dictionary<string,object> d,string name){object value;return d!=null&&d.TryGetValue(name,out value)?value as Dictionary<string,object>:null;}
  static string Val(Dictionary<string,object> d,string name){object value;return d!=null&&d.TryGetValue(name,out value)&&value!=null?Convert.ToString(value,CultureInfo.InvariantCulture):"";}
  static int Num(Dictionary<string,object> d,string name){int n;return Int32.TryParse(Val(d,name),NumberStyles.Integer,CultureInfo.InvariantCulture,out n)?n:0;}
  static string Identity(string s){return String.Join(" ",new string(SpotifyWindow.Normalize(s).Select(c=>Char.IsLetterOrDigit(c)?c:' ').ToArray()).Split((char[])null,StringSplitOptions.RemoveEmptyEntries));}
  internal static bool Match(SpotifyTrack t,Dictionary<string,object> candidate){
   if(candidate==null||Num(candidate,"restricted")!=0||Num(candidate,"instrumental")!=0||Num(candidate,"has_subtitles")==0)return false;
   if(Identity(t.title)!=Identity(Val(candidate,"track_name"))||Identity(t.artist)!=Identity(Val(candidate,"artist_name")))return false;
   if(!String.IsNullOrWhiteSpace(t.album)&&Identity(t.album)!=Identity(Val(candidate,"album_name")))return false;
   int seconds=Num(candidate,"track_length");
   if(t.durationMs.HasValue&&(seconds<=0||Math.Abs(t.durationMs.Value-seconds*1000L)>3000))return false;
   return !String.IsNullOrWhiteSpace(t.album)||t.durationMs.HasValue;
  }
  static Dictionary<string,object> Body(Dictionary<string,object> response){
   var msg=Obj(response,"message");var header=Obj(msg,"header");
   int status=Num(header,"status_code");if(status!=200)throw Error(status==0?500:status);
   var body=Obj(msg,"body");if(body==null)throw Error(404);return body;
  }
  // Injected transport in regression tests uses synthetic original text, never a live lyrics request.
  internal static LyricsResult Find(SpotifyTrack track,string apiKey,Func<string,Dictionary<string,string>,string,Dictionary<string,object>> request){
   var query=new Dictionary<string,string>{{"q_track",track.title},{"q_artist",track.artist}};
   if(!String.IsNullOrWhiteSpace(track.album))query.Add("q_album",track.album);
   var candidate=Obj(Body(request("matcher.track.get",query,apiKey)),"track");
   if(!Match(track,candidate))return Empty("Musixmatch: sin coincidencia segura de canción/edición.");
   string id=Val(candidate,"track_id");
   if(!System.Text.RegularExpressions.Regex.IsMatch(id,@"^[1-9][0-9]{0,15}$"))return Empty("Musixmatch: identificación no válida.");
   var parameters=new Dictionary<string,string>{{"track_id",id},{"subtitle_format","lrc"}};
   if(track.durationMs.HasValue){parameters.Add("f_subtitle_length",((long)Math.Round(track.durationMs.Value/1000.0)).ToString(CultureInfo.InvariantCulture));parameters.Add("f_subtitle_length_max_deviation","3");}
   var subtitle=Obj(Body(request("track.subtitle.get",parameters,apiKey)),"subtitle");
   if(subtitle==null||Num(subtitle,"restricted")!=0)return Empty("Musixmatch: letra no autorizada o no disponible.");
   var lrc=Val(subtitle,"subtitle_body");
   if(String.IsNullOrWhiteSpace(lrc))return Empty("Musixmatch: no hay sincronización disponible.");
   LyricLine[] parsed;
   try{parsed=SpotifyLyrics.Parse(lrc);}catch(InvalidDataException){return Empty("Musixmatch: la respuesta no contiene un LRC sincronizado válido.");}
   if(track.durationMs.HasValue&&parsed.Last().ms>track.durationMs.Value+3000)return Empty("Musixmatch: tiempos incompatibles con esta edición.");
   string notice=SpotifyNowPlaying.Clean(Val(subtitle,"lyrics_copyright"),500);
   if(String.IsNullOrWhiteSpace(notice))notice=SpotifyNowPlaying.Clean(Val(subtitle,"subtitle_copyright"),500);
   return new LyricsResult{lines=parsed,source="musixmatch",status="Letra sincronizada · Musixmatch",notice=notice};
  }
  static Dictionary<string,object> Request(string method,Dictionary<string,string> values,string apiKey){
   if(method!="matcher.track.get"&&method!="track.subtitle.get")throw new InvalidDataException();
   string query=String.Join("&",values.Select(p=>Uri.EscapeDataString(p.Key)+"="+Uri.EscapeDataString(p.Value)));
   var url=new Uri("https://api.musixmatch.com/ws/1.1/"+method+"?format=json&"+query+"&apikey="+Uri.EscapeDataString(apiKey));
   ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
   var request=(HttpWebRequest)WebRequest.Create(url);request.AllowAutoRedirect=false;request.Timeout=5000;request.ReadWriteTimeout=4000;request.Accept="application/json";request.UserAgent="EchoDesk/1.4.0";request.AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate;
   try{
    using(var response=(HttpWebResponse)request.GetResponse()){
     if(response.StatusCode!=HttpStatusCode.OK)throw Error((int)response.StatusCode);
     using(var stream=response.GetResponseStream())using(var mem=new MemoryStream()){
      byte[] buffer=new byte[8192];int n;
      while((n=stream.Read(buffer,0,buffer.Length))>0){if(mem.Length+n>524288)throw new InvalidDataException();mem.Write(buffer,0,n);}
      return new JavaScriptSerializer{MaxJsonLength=524288,RecursionLimit=32}.Deserialize<Dictionary<string,object>>(Encoding.UTF8.GetString(mem.ToArray()));
     }
    }
   }catch(WebException e){using(var response=e.Response as HttpWebResponse){if(response!=null)throw Error((int)response.StatusCode);}throw new ProviderException("Musixmatch: error de conexión.",60);}
  }
 }
 static class SpotifyNowPlaying {
  static readonly object cacheLock=new object();
  static SpotifyTrack latest=Unavailable("Esperando a Spotify");
  static bool reading;
  static DateTime checkedAt=DateTime.MinValue;
  static DateTime artworkAt=DateTime.MinValue;
  static DateTime windowClockUntil=DateTime.MinValue;
  static string artworkKey="",cachedArtwork=null;
  static SpotifyTrack Unavailable(string message){
   return new SpotifyTrack{title="",artist="",artwork=null,status=message,source="none"};
  }
  internal static string Clean(string value,int max){
   if(String.IsNullOrWhiteSpace(value))return "";
   string clean=value.Replace('\r',' ').Replace('\n',' ').Trim();
   return clean.Length>max?clean.Substring(0,max):clean;
  }
  // Spotify often exposes "artist - track" as its own window title, but
  // not always; never use a Chrome title or guess an ambiguous split.
  internal static SpotifyTrack ParseWindowTitle(string caption){
   string[] parts=(caption??"").Split(new[]{" - "},StringSplitOptions.None);
   if(parts.Length<2)return null;
   string artist=Clean(parts[0],180),title=Clean(String.Join(" - ",parts.Skip(1)),240);
   if(parts.Length!=2&&SpotifyArtwork.KnownTrackId(title,artist,null)==null)return null;
   if(artist==""||title==""||String.Equals(artist,"Spotify",StringComparison.OrdinalIgnoreCase)||
      String.Equals(title,"Spotify",StringComparison.OrdinalIgnoreCase)||
      String.Equals(artist,"Spotify Premium",StringComparison.OrdinalIgnoreCase)||
      String.Equals(title,"Spotify Premium",StringComparison.OrdinalIgnoreCase))return null;
   return new SpotifyTrack{artist=artist,title=title,artwork=null,status="Spotify",source="window"};
  }
  static SpotifyTrack FromWindow(bool wantClock){
   var candidates=new List<SpotifyTrack>();
   IntPtr uniqueHandle=IntPtr.Zero;string uniqueCaption=null;int windowCount=0;
   int session;using(var p=Process.GetCurrentProcess())session=p.SessionId;
   foreach(var process in Process.GetProcessesByName("Spotify")){
    using(process){try{
     if(process.HasExited||process.SessionId!=session||process.MainWindowHandle==IntPtr.Zero)continue;
     string caption=process.MainWindowTitle;var item=ParseWindowTitle(caption);
     if(item!=null)windowCount++;
     if(item!=null&&!candidates.Any(x=>x.title==item.title&&x.artist==item.artist)){candidates.Add(item);uniqueHandle=process.MainWindowHandle;uniqueCaption=caption;}
    }catch(InvalidOperationException){}}
   }
   if(candidates.Count!=1)return Unavailable("Abre Spotify y reproduce una canción en esta PC");
   var track=candidates[0];
   if(wantClock&&windowCount==1){
    var clock=SpotifyWindow.TryClock(uniqueHandle,uniqueCaption);
    if(clock!=null){track.positionMs=clock.positionMs;track.durationMs=clock.durationMs;track.playing=clock.playing;track.rate=clock.rate;track.timelineSource=clock.timelineSource;track.SampledUtc=clock.SampledUtc;track.status=clock.playing==true?"Reproduciendo":"En pausa";}
   }
   return track;
  }
  internal static bool SameTrack(string oldKey,string newKey){return !String.IsNullOrEmpty(newKey)&&String.Equals(oldKey,newKey,StringComparison.Ordinal);}
  static string ReadArtwork(IRandomAccessStreamReference thumbnail){
   if(thumbnail==null)return null;
   // Limit incoming bytes and image dimensions; re-encode a small local
   // thumbnail rather than returning untrusted media or an external URL.
   using(var stream=SpotifyMedia.Wait(thumbnail.OpenReadAsync())){
    if(stream==null||stream.Size==0||stream.Size>2097152)return null;
    uint size=(uint)stream.Size;
    using(var reader=new DataReader(stream.GetInputStreamAt(0))){
     if(SpotifyMedia.Wait<uint>(reader.LoadAsync(size))!=size)return null;
     var bytes=new byte[size];reader.ReadBytes(bytes);
     return EncodeArtwork(bytes);
    }
   }
  }
  internal static string EncodeArtwork(byte[] bytes){
   if(bytes==null||bytes.Length==0||bytes.Length>2097152)return null;
   using(var input=new MemoryStream(bytes))
   using(var original=Image.FromStream(input,false,true)){
    if(original.Width<=0||original.Height<=0||original.Width>4096||original.Height>4096)return null;
    float ratio=Math.Min(1f,256f/Math.Max(original.Width,original.Height));
    int width=Math.Max(1,(int)(original.Width*ratio)),height=Math.Max(1,(int)(original.Height*ratio));
    using(var bitmap=new Bitmap(width,height))
    using(var graphics=Graphics.FromImage(bitmap))
    using(var output=new MemoryStream()){
     graphics.Clear(Color.FromArgb(18,22,27));graphics.DrawImage(original,0,0,width,height);
     bitmap.Save(output,System.Drawing.Imaging.ImageFormat.Png);
     if(output.Length>524288)return null;
     return "data:image/png;base64,"+Convert.ToBase64String(output.ToArray());
    }
   }
  }
  internal static long ProjectPosition(long position,long duration,bool playing,double rate,double elapsedMs){
   if(Double.IsNaN(rate)||Double.IsInfinity(rate)||rate<=0||rate>4)rate=1;
   if(Double.IsNaN(elapsedMs)||Double.IsInfinity(elapsedMs)||elapsedMs<0)elapsedMs=0;
   double next=position+(playing?elapsedMs*rate:0);
   return (long)Math.Max(0,Math.Min(duration,next));
  }
  static SpotifyTrack Sample(SpotifyTrack t,GlobalSystemMediaTransportControlsSession media){
   try{
    var playback=media.GetPlaybackInfo();
    var state=playback.PlaybackStatus;
    if(state!=GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing&&state!=GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused)return t;
    var time=media.GetTimelineProperties();if(time==null)return t;
    double duration=(time.EndTime-time.StartTime).TotalMilliseconds;
    double pos=(time.Position-time.StartTime).TotalMilliseconds;
    var now=DateTimeOffset.UtcNow;
    if(duration<=0||duration>14400000||pos<0||pos>duration+1000||time.LastUpdatedTime==DateTimeOffset.MinValue||time.LastUpdatedTime>now.AddSeconds(2))return t;
    bool playing=state==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
    double rate=playback.PlaybackRate??1.0;
    if(Double.IsNaN(rate)||Double.IsInfinity(rate)||rate<=0||rate>4)rate=1;
    t.positionMs=ProjectPosition((long)pos,(long)duration,playing,rate,(now-time.LastUpdatedTime).TotalMilliseconds);
    t.durationMs=(long)duration;t.playing=playing;t.rate=rate;t.SampledUtc=now.UtcDateTime;t.timelineSource="windows";
    t.status=playing?"Reproduciendo":"En pausa";
   }catch{}
   return t;
  }
  internal static SpotifyTrack CurrentPosition(SpotifyTrack track,DateTime now){
   var copy=track.Copy();
   if(copy.positionMs.HasValue&&copy.durationMs.HasValue&&copy.SampledUtc!=DateTime.MinValue){
    if((now-copy.SampledUtc).TotalSeconds>10){copy.positionMs=null;copy.durationMs=null;copy.playing=null;copy.timelineSource=null;}
    else copy.positionMs=ProjectPosition(copy.positionMs.Value,copy.durationMs.Value,copy.playing==true,copy.rate,(now-copy.SampledUtc).TotalMilliseconds);
    copy.SampledUtc=now;
   }
   return copy;
  }
  static SpotifyTrack Read(bool wantClock){
   try{
    var manager=SpotifyMedia.Wait(GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
    var media=SpotifyMedia.SelectSession(manager.GetSessions(),candidate=>candidate.SourceAppUserModelId);
    var playback=media.GetPlaybackInfo();
    var state=playback.PlaybackStatus;
    if(state==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Closed||
       state==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Stopped)return Unavailable("Spotify sin reproducción");
    var properties=SpotifyMedia.Wait(media.TryGetMediaPropertiesAsync());
    if(properties==null||String.IsNullOrWhiteSpace(properties.Title))return FromWindow(wantClock);
    string key=(properties.Title??"")+"\0"+(properties.Artist??"")+"\0"+(properties.AlbumTitle??"");
    // The old picture is invalidated immediately on track changes. For a
    // missing image, retry periodically; metadata still works without it.
    if(!SameTrack(artworkKey,key)){artworkKey=key;cachedArtwork=null;artworkAt=DateTime.MinValue;}
    if(cachedArtwork==null&&(DateTime.UtcNow-artworkAt).TotalSeconds>=10){
     artworkAt=DateTime.UtcNow;
     try{cachedArtwork=ReadArtwork(properties.Thumbnail);}catch{cachedArtwork=null;}
    }
    // Reading a thumbnail can overlap a skip. Check the current item's
    // identity again before exposing a possibly stale cover.
    string status=state==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing?"Reproduciendo":state==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused?"En pausa":"Spotify";
    var result=Sample(new SpotifyTrack{title=Clean(properties.Title,240),artist=Clean(properties.Artist,180),album=Clean(properties.AlbumTitle,180),artwork=cachedArtwork,status=status,source="session"},media);
    if(wantClock&&!result.positionMs.HasValue){
     var window=FromWindow(true);
     if(window.positionMs.HasValue&&String.Equals(result.title,window.title,StringComparison.OrdinalIgnoreCase)&&String.Equals(result.artist,window.artist,StringComparison.OrdinalIgnoreCase)){
      result.positionMs=window.positionMs;result.durationMs=window.durationMs;result.playing=window.playing;result.rate=window.rate;result.timelineSource=window.timelineSource;result.SampledUtc=window.SampledUtc;
     }
    }
    var confirmed=SpotifyMedia.Wait(media.TryGetMediaPropertiesAsync());
    if(confirmed==null||key!=(confirmed.Title??"")+"\0"+(confirmed.Artist??"")+"\0"+(confirmed.AlbumTitle??"")){
     artworkKey="";cachedArtwork=null;return Unavailable("Actualizando canción…");
    }
    return result;
   }catch(SpotifySessionMissingException){artworkKey="";cachedArtwork=null;return FromWindow(wantClock);}
   catch(InvalidOperationException){artworkKey="";cachedArtwork=null;return FromWindow(wantClock);}
   catch(Exception){artworkKey="";cachedArtwork=null;return FromWindow(wantClock);}
  }
  internal static SpotifyTrack CurrentForCover(){
   lock(cacheLock){return (DateTime.UtcNow-checkedAt).TotalSeconds<=10&&!String.IsNullOrWhiteSpace(latest.title)&&!String.IsNullOrWhiteSpace(latest.artist)?latest:null;}
  }
  internal static SpotifyTrack Get(bool lyricsView=false){
   // A single background reader for all clients; a slow Windows thumbnail
   // must not lock the TCP server or delay playback buttons.
   lock(cacheLock){
    if(lyricsView)windowClockUntil=DateTime.UtcNow.AddSeconds(4);
    bool wantClock=DateTime.UtcNow<windowClockUntil;
    if(!reading&&(DateTime.UtcNow-checkedAt).TotalSeconds>=(wantClock?0.8:2)){
     reading=true;
     ThreadPool.QueueUserWorkItem(_=>{
      SpotifyTrack result;
      try{result=Read(wantClock);}catch{result=Unavailable("No se pudo leer la reproducción de Spotify");}
      lock(cacheLock){latest=result;checkedAt=DateTime.UtcNow;reading=false;}
     });
    }
    return (DateTime.UtcNow-checkedAt).TotalSeconds>10?Unavailable("Actualizando canción…"):SpotifyArtwork.WithFallback(CurrentPosition(latest,DateTime.UtcNow));
   }
  }
 }
 // Public catalogue fallback. No credentials, tokens or playback history
 // are transmitted. Only the current track/artist are queried when needed.
 static class SpotifyArtwork {
  sealed class Entry {public string Art,Status;public DateTime Expires;}
  sealed class Candidate {public string Group,Release,Date;public int Rank;}
  internal sealed class Lookup {public string Art,Status;}
  static readonly object gate=new object();
  static readonly Dictionary<string,Entry> entries=new Dictionary<string,Entry>();
  static bool working;
  static DateTime nextRequest=DateTime.MinValue;
  static DateTime cataloguePausedUntil=DateTime.MinValue;
  static DateTime deezerPausedUntil=DateTime.MinValue;
  internal static string Key(SpotifyTrack t){return (t.title??"")+"\0"+(t.artist??"")+"\0"+(t.album??"");}
  // Only explicit user imports are written locally. No playback history is retained.
  static string LibraryPath(SpotifyTrack t,string extension){
   byte[] hash;using(var sha=SHA256.Create())hash=sha.ComputeHash(Encoding.UTF8.GetBytes(Key(t)));
   return Path.Combine(Server.Dir,"covers",BitConverter.ToString(hash).Replace("-","").ToLowerInvariant()+extension);
  }
  static void WriteLocal(string path,string value){
   Directory.CreateDirectory(Path.GetDirectoryName(path));string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
   try{File.WriteAllText(temp,value,new UTF8Encoding(false));if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);}
   finally{if(File.Exists(temp))File.Delete(temp);}
  }
  static string ReadLocal(SpotifyTrack t,string extension,int limit){
   try{string path=LibraryPath(t,extension);var info=new FileInfo(path);return info.Exists&&info.Length<=limit?File.ReadAllText(path):null;}catch{return null;}
  }
  internal static string TrackId(string link){
   string id=null;Uri uri;
   if((link??"").StartsWith("spotify:track:",StringComparison.Ordinal))id=link.Substring(14);
   else if(Uri.TryCreate(link,UriKind.Absolute,out uri)&&uri.Scheme=="https"&&uri.Host=="open.spotify.com"&&uri.IsDefaultPort&&uri.UserInfo==""){
    var parts=uri.AbsolutePath.Trim('/').Split('/');
    if(parts.Length==2&&parts[0]=="track")id=parts[1];
   }
   return id!=null&&id.Length==22&&id.All(ch=>(ch>='0'&&ch<='9')||(ch>='a'&&ch<='z')||(ch>='A'&&ch<='Z'))?id:null;
  }
  static void Invalidate(SpotifyTrack t){entries.Remove(Key(t));}
  internal static void SaveLink(SpotifyTrack t,string link){
   string id=TrackId(link);if(id==null)throw new Exception("Pega un enlace de canción de open.spotify.com/track/.");
   lock(gate){WriteLocal(LibraryPath(t,".link"),id);File.Delete(LibraryPath(t,".cover"));Invalidate(t);}
  }
  internal static void SaveImage(SpotifyTrack t,string data){
   const string prefix="data:image/png;base64,";
   if(String.IsNullOrEmpty(data)||data.Length>700000||!data.StartsWith(prefix,StringComparison.Ordinal))throw new Exception("Imagen inválida.");
   var bytes=Convert.FromBase64String(data.Substring(prefix.Length));
   if(!IsCoverImage(bytes))throw new Exception("Imagen inválida.");
   string art=SpotifyNowPlaying.EncodeArtwork(bytes);
   if(art==null)throw new Exception("No se pudo leer la imagen.");
   lock(gate){WriteLocal(LibraryPath(t,".cover"),art);File.Delete(LibraryPath(t,".link"));Invalidate(t);}
  }
  internal static void RemoveLocal(SpotifyTrack t){
   lock(gate){if(Directory.Exists(Path.Combine(Server.Dir,"covers"))){File.Delete(LibraryPath(t,".cover"));File.Delete(LibraryPath(t,".link"));}Invalidate(t);}
  }
  static string TitleKey(string title){return String.Join(" ",new string(SpotifyWindow.Normalize(title).Select(ch=>Char.IsLetterOrDigit(ch)?ch:' ').ToArray()).Split((char[])null,StringSplitOptions.RemoveEmptyEntries));}
  static bool KnownCredit(string value,string primary,params string[] others){
   var parts=(value??"").Split(new[]{",",";"," & "," feat. "," x "},StringSplitOptions.RemoveEmptyEntries).Select(Normal).Where(x=>x!="").ToArray();
   var all=new[]{primary}.Concat(others).Select(Normal).ToArray();
   return parts.Length>0&&parts.Contains(Normal(primary))&&parts.Distinct().Count()==parts.Length&&parts.All(x=>all.Contains(x));
  }
  // Verified public track URLs supplied as a small starter catalogue.
  // Do not ship copyrighted image files or claim a full Spotify search API.
  internal static string KnownTrackId(string title,string artist,string album){
   string t=TitleKey(title),a=TitleKey(album);
   if(t=="bichiyal"&&(a==""||a=="yhlqmdlg")&&KnownCredit(artist,"Bad Bunny","Yaviah"))return "4j4w4CXm6BSr0s25wAWrrX";
   if(t=="suerte"&&(a==""||a=="suerte"||a=="suerte single")&&KnownCredit(artist,"Yan Block","RaiNao","Slow Jamz"))return "6pJj7JbS6TXCZW19BzXot6";
   if(t=="de lejitos remix"&&(a==""||a=="la voz favorita"||a=="de lejitos remix"||a=="de lejitos remix single")&&KnownCredit(artist,"Jay Wheeler","Omar Courtz"))return "5dgREmLlxVJn6h8U0CofEo";
   return null;
  }
  internal static SpotifyTrack WithFallback(SpotifyTrack track){
   if(track==null||!String.IsNullOrEmpty(track.artwork)||String.IsNullOrWhiteSpace(track.title)||String.IsNullOrWhiteSpace(track.artist))return track;
   string key=Key(track),art=null,status="Buscando portada…";
   lock(gate){
    string local=ReadLocal(track,".cover",700000);
    Entry entry;var now=DateTime.UtcNow;
    if(!String.IsNullOrEmpty(local)&&local.StartsWith("data:image/png;base64,",StringComparison.Ordinal)){art=local;status="Portada de biblioteca local";}
    else if(entries.TryGetValue(key,out entry)&&entry.Expires>now){
     art=entry.Art;status=entry.Status;
    }else if(!working&&now>=nextRequest){
     working=true;nextRequest=now.AddSeconds(3);
     string title=track.title,artist=track.artist,album=track.album;
     string saved=ReadLocal(track,".link",64);
     string linkId=String.IsNullOrEmpty(saved)?null:TrackId("spotify:track:"+saved);
     ThreadPool.QueueUserWorkItem(_=>{
      Lookup result=new Lookup{Status="Portada: error inesperado"};
      try{result=Find(title,artist,album,linkId);}catch{}
      finally{
       lock(gate){
        if(entries.Count>=48&&!entries.ContainsKey(key))entries.Remove(entries.OrderBy(x=>x.Value.Expires).First().Key);
        if(ReadLocal(track,".link",64)==saved)
         entries[key]=new Entry{Art=result.Art,Status=result.Status,Expires=DateTime.UtcNow.AddMinutes(result.Art==null?1:60)};
        working=false;nextRequest=DateTime.UtcNow.AddSeconds(2);
       }
      }
     });
    }
   }
   // Never mutate the shared media snapshot; a previous lookup can only
   // populate its own key, never the artwork for a different song.
   var copy=track.Copy();copy.artwork=art;copy.status=art==null?status:track.status+" · "+status;return copy;
  }
  static string Value(Dictionary<string,object> d,string field){
   object v;return d!=null&&d.TryGetValue(field,out v)&&v!=null?Convert.ToString(v,CultureInfo.InvariantCulture):"";
  }
  static Dictionary<string,object> Object(Dictionary<string,object> d,string field){
   object v;return d!=null&&d.TryGetValue(field,out v)?v as Dictionary<string,object>:null;
  }
  static IEnumerable<Dictionary<string,object>> Items(Dictionary<string,object> d,string field){
   object v;if(d==null||!d.TryGetValue(field,out v))yield break;
   var items=v as System.Collections.IEnumerable;if(items==null||v is string||v is Dictionary<string,object>)yield break;
   foreach(var o in items){var item=o as Dictionary<string,object>;if(item!=null)yield return item;}
  }
  static string Normal(string s){
   return String.Join(" ",SpotifyWindow.Normalize(s).Split((char[])null,StringSplitOptions.RemoveEmptyEntries));
  }
  static bool Equal(string a,string b){return !String.IsNullOrWhiteSpace(a)&&Normal(a)==Normal(b);}
  // Preserve version words while tolerating punctuation and edition naming.
  internal static bool SameTitle(string a,string b){return TitleKey(a)!=""&&TitleKey(a)==TitleKey(b);}
  static string AlbumKey(string a){
   string key=TitleKey(a);
   return key.EndsWith(" single",StringComparison.Ordinal)?key.Substring(0,key.Length-7):key;
  }
  internal static bool SameAlbum(string a,string b){return AlbumKey(a)!=""&&AlbumKey(a)==AlbumKey(b);}
  static string[] CreditParts(string value){
   return System.Text.RegularExpressions.Regex.Split(Normal(value),@"\s*(?:,|;)\s*|\s+(?:feat\.?|ft\.?|featuring|&|x)\s+").Select(Normal).Where(x=>x!="").Distinct().ToArray();
  }
  internal static bool CreditSetMatches(IEnumerable<string> names,string artist){
   var expected=CreditParts(artist);var actual=names.Select(Normal).Where(x=>x!="").Distinct().ToArray();
   if(actual.Length==0||expected.Length==0)return false;
   if(actual.Length==1&&Equal(actual[0],artist))return true;
   return expected.Length==actual.Length&&expected.All(x=>actual.Contains(x));
  }
  // MusicBrainz omits the credited-name field when the canonical name is
  // adequate. Read artist.name as well, not merely the optional top-level name.
  static string ArtistName(Dictionary<string,object> credit,bool canonical){
   string name=Value(credit,"name"),standard=Value(Object(credit,"artist"),"name");
   return canonical?(standard!=""?standard:name):(name!=""?name:standard);
  }
  static bool MatchesCredit(Dictionary<string,object> rec,string artist){
   var credits=Items(rec,"artist-credit").ToArray();
   if(credits.Length==0)return false;
   foreach(bool canonical in new[]{false,true}){
    var names=credits.Select(c=>ArtistName(c,canonical)).ToArray();
    if(names.Any(n=>n==""))continue;
    string joined=String.Concat(credits.Select((c,i)=>names[i]+(i<credits.Length-1?Value(c,"joinphrase"):"")));
    if(Equal(joined,artist)||Equal(String.Join(", ",names),artist)||Equal(String.Join(" & ",names),artist)||Equal(String.Join(" feat. ",names),artist)||CreditSetMatches(names,artist))return true;
   }
   return false;
  }
  static List<Candidate> MatchCandidates(string json,string title,string artist,string album){
   var root=new JavaScriptSerializer{MaxJsonLength=4194304,RecursionLimit=40}.Deserialize<Dictionary<string,object>>(json);
   var results=new List<Candidate>();
   foreach(var rec in Items(root,"recordings")){
    if(!SameTitle(Value(rec,"title"),title)||!MatchesCredit(rec,artist))continue;
    foreach(var release in Items(rec,"releases")){
     string status=Value(release,"status");
     if(status!=""&&!String.Equals(status,"Official",StringComparison.OrdinalIgnoreCase))continue;
     var group=Object(release,"release-group");
     string gid=Value(group,"id"),rid=Value(release,"id"),type=Value(group,"primary-type");
     Guid parsed;gid=Guid.TryParse(gid,out parsed)?parsed.ToString("D"):null;
     rid=Guid.TryParse(rid,out parsed)?parsed.ToString("D"):null;
     if(gid==null&&rid==null)continue;
     if(type!=""&&type!="Album"&&type!="Single"&&type!="EP")continue;
     object raw;
     bool secondary=group!=null&&group.TryGetValue("secondary-types",out raw)&&raw is System.Collections.IEnumerable&&((System.Collections.IEnumerable)raw).Cast<object>().Any(x=>!String.IsNullOrWhiteSpace(Convert.ToString(x)));
     bool albumKnown=!String.IsNullOrWhiteSpace(album);
     bool albumMatches=SameAlbum(Value(release,"title"),album)||SameAlbum(Value(group,"title"),album);
     if(albumKnown&&!albumMatches)continue;
     if(secondary&&!albumMatches)continue;
     string date=Value(release,"date");if(date.Length<4)date=Value(rec,"first-release-date");if(date.Length<4)date="9999";
     int rank=SameTitle(Value(group,"title"),title)||SameTitle(Value(release,"title"),title)?0:1;
     results.Add(new Candidate{Group=gid,Release=rid,Date=date,Rank=rank});
    }
   }
   return results.OrderBy(c=>c.Rank).ThenBy(c=>c.Date,StringComparer.Ordinal).ToList();
  }
  internal static string[] Candidates(string json,string title,string artist,string album){
   return MatchCandidates(json,title,artist,album).Select(c=>c.Group).Where(x=>x!=null).Distinct().Take(3).ToArray();
  }
  // Try a group's representative cover and the specific matching release.
  // Some groups have no chosen cover even when the edition has a front image.
  internal static string[] CoverPaths(string json,string title,string artist,string album){
   var paths=new List<string>();
   foreach(var candidate in MatchCandidates(json,title,artist,album)){
    if(candidate.Group!=null)paths.Add("release-group/"+candidate.Group);
    if(candidate.Release!=null)paths.Add("release/"+candidate.Release);
   }
   return paths.Distinct().Take(8).ToArray();
  }
  static string Quote(string s){return "\""+(s??"").Replace("\\","\\\\").Replace("\"","\\\"")+"\"";}
  internal static bool Allowed(Uri uri,bool cover){
   if(uri==null||uri.Scheme!="https"||!uri.IsDefaultPort||!String.IsNullOrEmpty(uri.UserInfo))return false;
   string host=uri.Host.ToLowerInvariant();
   return cover?(host=="coverartarchive.org"||host=="archive.org"||host.EndsWith(".archive.org",StringComparison.Ordinal)):host=="musicbrainz.org";
  }
  internal static bool SpotifyAllowed(Uri uri,bool cover){
   if(uri==null||uri.Scheme!="https"||!uri.IsDefaultPort||uri.UserInfo!="")return false;
   return cover?(uri.Host=="i.scdn.co"||uri.Host=="image-cdn-fa.spotifycdn.com"||uri.Host=="image-cdn-ak.spotifycdn.com")&&uri.AbsolutePath.StartsWith("/image/",StringComparison.Ordinal):uri.Host=="open.spotify.com"&&uri.AbsolutePath=="/oembed";
  }
  internal static bool DeezerAllowed(Uri uri,bool cover){
   if(uri==null||uri.Scheme!="https"||!uri.IsDefaultPort||uri.UserInfo!="")return false;
   if(cover)return (uri.Host=="cdn-images.dzcdn.net"||uri.Host=="e-cdns-images.dzcdn.net"||uri.Host=="cdns-images.dzcdn.net")&&uri.AbsolutePath.StartsWith("/images/cover/",StringComparison.Ordinal);
   return uri.Host=="api.deezer.com"&&(uri.AbsolutePath=="/search"||System.Text.RegularExpressions.Regex.IsMatch(uri.AbsolutePath,@"^/track/[0-9]{1,20}$"));
  }
  static byte[] Fetch(Uri uri,bool cover,int limit,bool spotify=false,bool deezer=false){
   for(int redirect=0;redirect<5;redirect++){
    if(!(deezer?DeezerAllowed(uri,cover):spotify?SpotifyAllowed(uri,cover):Allowed(uri,cover)))throw new InvalidDataException("Destino de imagen no permitido");
    var request=(HttpWebRequest)WebRequest.Create(uri);
    request.AllowAutoRedirect=false;request.Timeout=deezer?5000:cover?12000:8000;request.ReadWriteTimeout=deezer?5000:cover?12000:8000;
    request.UserAgent="EchoDesk/1.4.0 (https://github.com/Miguel0708/EchoDesk)";
    request.Accept=cover?"image/*":"application/json";
    using(var response=(HttpWebResponse)request.GetResponse()){
     int status=(int)response.StatusCode;
     if(status>=300&&status<400){
      string location=response.Headers["Location"];Uri next;
      if(String.IsNullOrEmpty(location)||!Uri.TryCreate(uri,location,out next))throw new InvalidDataException("Redirección inválida");
      if(next.Scheme=="http")next=new UriBuilder(next){Scheme="https",Port=-1}.Uri;
      uri=next;continue;
     }
     if(status!=200||response.ContentLength>limit)throw new InvalidDataException("Respuesta de tamaño o estado inválido");
     using(var stream=response.GetResponseStream())using(var output=new MemoryStream()){
      var buffer=new byte[8192];int n;var timer=Stopwatch.StartNew();
      while((n=stream.Read(buffer,0,buffer.Length))>0){
       if(output.Length+n>limit||timer.Elapsed.TotalSeconds>10)throw new InvalidDataException("Respuesta demasiado grande o lenta");output.Write(buffer,0,n);
      }
      return output.ToArray();
     }
    }
   }
   throw new InvalidDataException("Demasiadas redirecciones");
  }
  internal static string NetworkMessage(WebException e,string service){
   using(var response=e.Response as HttpWebResponse){
    if(response!=null)return service+": HTTP "+(int)response.StatusCode;
   }
   switch(e.Status){
    case WebExceptionStatus.NameResolutionFailure:
    case WebExceptionStatus.ProxyNameResolutionFailure:return service+": error DNS";
    case WebExceptionStatus.Timeout:return service+": tiempo agotado";
    case WebExceptionStatus.TrustFailure:
    case WebExceptionStatus.SecureChannelFailure:return service+": error HTTPS";
    default:return service+": sin conexión";
   }
  }
  internal static bool IsCoverImage(byte[] data){
   if(data==null||data.Length<8)return false;
   return (data[0]==0xff&&data[1]==0xd8&&data[2]==0xff)||(data[0]==137&&data[1]==80&&data[2]==78&&data[3]==71&&data[4]==13&&data[5]==10&&data[6]==26&&data[7]==10);
  }
  static byte[] Search(string query){
   return Fetch(new Uri("https://musicbrainz.org/ws/2/recording/?fmt=json&limit=25&query="+Uri.EscapeDataString(query)),false,4194304);
  }
  internal static Lookup SpotifyPreview(string id,string title){
   try{
    if(TrackId("spotify:track:"+id)==null)throw new InvalidDataException();
    var uri=new Uri("https://open.spotify.com/oembed?url="+Uri.EscapeDataString("https://open.spotify.com/track/"+id));
    var json=new JavaScriptSerializer{MaxJsonLength=131072,RecursionLimit=16}.Deserialize<Dictionary<string,object>>(Encoding.UTF8.GetString(Fetch(uri,false,131072,true)));
    if(TitleKey(Value(json,"title"))!=TitleKey(title))return new Lookup{Status="Spotify: título no coincide"};
    Uri image;if(!Uri.TryCreate(Value(json,"thumbnail_url"),UriKind.Absolute,out image))return new Lookup{Status="Spotify: sin miniatura"};
    if(!SpotifyAllowed(image,true))return new Lookup{Status="Spotify: servidor de imagen no permitido"};
    var bytes=Fetch(image,true,2097152,true);
    if(!IsCoverImage(bytes))return new Lookup{Status="Spotify: formato no válido"};
    string art=SpotifyNowPlaying.EncodeArtwork(bytes);
    return new Lookup{Art=art,Status=art==null?"Spotify: imagen no válida":"Portada de Spotify"};
   }catch(WebException e){return new Lookup{Status=NetworkMessage(e,"Spotify")};}
   catch(Exception){return new Lookup{Status="Spotify: respuesta inválida"};}
  }
  internal static int Backoff(int retryAfter){return Math.Min(900,Math.Max(60,retryAfter));}
  static int RetrySeconds(HttpWebResponse response){
   int delay;Int32.TryParse(response.Headers["Retry-After"],out delay);
   DateTime until;if(DateTime.TryParse(response.Headers["Retry-After"],CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out until))delay=(int)Math.Max(0,Math.Min(900,(until.ToUniversalTime()-DateTime.UtcNow).TotalSeconds));
   return Backoff(delay);
  }
  static Dictionary<string,object> DeezerJson(Uri uri){
   return new JavaScriptSerializer{MaxJsonLength=2097152,RecursionLimit=40}.Deserialize<Dictionary<string,object>>(Encoding.UTF8.GetString(Fetch(uri,false,2097152,false,true)));
  }
  internal static bool DeezerTrackMatches(Dictionary<string,object> track,string title,string artist,string album,bool detail){
   if(!SameTitle(Value(track,"title"),title))return false;
   var recordAlbum=Object(track,"album");
   if(!String.IsNullOrWhiteSpace(album)&&!SameAlbum(Value(recordAlbum,"title"),album))return false;
   string main=Value(Object(track,"artist"),"name");
   if(Equal(main,artist))return true;
   if(!detail)return main!=""&&CreditParts(artist).Contains(Normal(main));
   var credits=Items(track,"contributors").Select(x=>Value(x,"name")).Where(x=>x!="").ToArray();
   return CreditSetMatches(credits,artist);
  }
  static Uri DeezerCover(Dictionary<string,object> track){
   var recordAlbum=Object(track,"album");Uri uri;
   return Uri.TryCreate(Value(recordAlbum,"cover_medium"),UriKind.Absolute,out uri)&&DeezerAllowed(uri,true)?uri:null;
  }
  internal static Lookup FindDeezer(string title,string artist,string album){
   ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
   if(DateTime.UtcNow<deezerPausedUntil)return new Lookup{Status="Deezer: pausa temporal"};
   try{
    string primary=CreditParts(artist).FirstOrDefault()??artist;
    var result=DeezerJson(new Uri("https://api.deezer.com/search?limit=20&q="+Uri.EscapeDataString(title+" "+primary)));
    if(Object(result,"error")!=null){deezerPausedUntil=DateTime.UtcNow.AddSeconds(60);return new Lookup{Status="Deezer: servicio no disponible"};}
    var candidates=Items(result,"data").Where(x=>DeezerTrackMatches(x,title,artist,album,false)).OrderBy(x=>SameAlbum(Value(Object(x,"album"),"title"),title)?0:1).Take(4).ToArray();
    var timer=Stopwatch.StartNew();
    foreach(var candidate in candidates){
     if(timer.Elapsed.TotalSeconds>15)break;
     Dictionary<string,object> track=candidate;
     // Search results omit collaboration credits. Verify the full credits on the track endpoint.
     if(!Equal(Value(Object(candidate,"artist"),"name"),artist)){
      string id=Value(candidate,"id");
      if(id.Length==0||id.Length>20||!id.All(ch=>ch>='0'&&ch<='9'))continue;
      Thread.Sleep(1100);
      track=DeezerJson(new Uri("https://api.deezer.com/track/"+id));
      if(!DeezerTrackMatches(track,title,artist,album,true))continue;
     }
     Uri cover=DeezerCover(track)??DeezerCover(candidate);
     if(cover==null)continue;
     try{
      var bytes=Fetch(cover,true,2097152,false,true);
      if(!IsCoverImage(bytes))continue;
      string art=SpotifyNowPlaying.EncodeArtwork(bytes);
      if(art!=null)return new Lookup{Art=art,Status="Portada de Deezer"};
     }catch(WebException ex){
      var failed=ex.Response as HttpWebResponse;
      if(failed!=null&&(int)failed.StatusCode==404){failed.Dispose();continue;}
      throw;
     }catch(ArgumentException){continue;}
     catch(InvalidDataException){continue;}
    }
    return new Lookup{Status="Deezer: sin coincidencia"};
   }catch(WebException e){
    var response=e.Response as HttpWebResponse;
    if(response!=null&&((int)response.StatusCode==429||(int)response.StatusCode==503))deezerPausedUntil=DateTime.UtcNow.AddSeconds(RetrySeconds(response));
    return new Lookup{Status=NetworkMessage(e,"Deezer")};
   }catch(Exception){return new Lookup{Status="Deezer: respuesta inválida"};}
  }
  internal static Lookup Find(string title,string artist,string album,string explicitId=null){
   ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
   string id=explicitId??KnownTrackId(title,artist,album);
   var failures=new List<string>();
   if(id!=null){var spotify=SpotifyPreview(id,title);if(spotify.Art!=null)return spotify;failures.Add(spotify.Status);}
   var alternate=FindDeezer(title,artist,album);
   if(alternate.Art!=null)return alternate;
   failures.Add(alternate.Status);
   if(DateTime.UtcNow>=cataloguePausedUntil){
    var result=FindCatalogue(title,artist,album);
    if(result.Art!=null)return result;
    failures.Add(result.Status);
   }else failures.Add("MusicBrainz: pausa temporal");
   return new Lookup{Status=String.Join(" · ",failures)};
  }
  static Lookup FindCatalogue(string title,string artist,string album){
   ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
   string query="recording:"+Quote(title)+" AND artist:"+Quote(artist)+" AND status:official";
   if(!String.IsNullOrWhiteSpace(album))query+=" AND release:"+Quote(album);
   string[] paths;
   try{
    var payload=Search(query);
    paths=CoverPaths(Encoding.UTF8.GetString(payload),title,artist,album);
    // Different catalogues format joint credits differently. Search the first
    // explicitly comma-separated artist if needed, but still verify all artists.
    if(paths.Length==0){
     string primary=CreditParts(artist).FirstOrDefault()??artist;
     Thread.Sleep(1100);
     string retry="recording:"+Quote(TitleKey(title))+" AND artistname:"+Quote(primary)+" AND status:official";
     paths=CoverPaths(Encoding.UTF8.GetString(Search(retry)),title,artist,album);
    }
   }catch(WebException e){
    var response=e.Response as HttpWebResponse;
    if(response!=null&&((int)response.StatusCode==503||(int)response.StatusCode==429)){
     int delay;Int32.TryParse(response.Headers["Retry-After"],out delay);
     DateTime until;if(DateTime.TryParse(response.Headers["Retry-After"],CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out until))delay=(int)Math.Max(0,Math.Min(900,(until.ToUniversalTime()-DateTime.UtcNow).TotalSeconds));
     cataloguePausedUntil=DateTime.UtcNow.AddSeconds(Backoff(delay));
    }
    return new Lookup{Status=NetworkMessage(e,"MusicBrainz")};
   }
   catch(Exception){return new Lookup{Status="MusicBrainz: respuesta inválida"};}
   if(paths.Length==0)return new Lookup{Status="MusicBrainz: sin coincidencia"};
   string error="Portada: no encontrada";
   var timer=Stopwatch.StartNew();
   foreach(string path in paths){
    if(timer.Elapsed.TotalSeconds>48)break;
    try{
     var bytes=Fetch(new Uri("https://coverartarchive.org/"+path+"/front-250"),true,2097152);
     if(!IsCoverImage(bytes)){error="Portada: formato no válido";continue;}
     var art=SpotifyNowPlaying.EncodeArtwork(bytes);
     if(art!=null)return new Lookup{Art=art,Status="Portada de MusicBrainz"};
     error="Portada: imagen no válida";
    }catch(WebException e){
     // A group image may be on a slow or unavailable archive node. Continue
     // to the next edition on a timeout, 404 or transient server error.
     var response=e.Response as HttpWebResponse;
     int code=response==null?0:(int)response.StatusCode;
     if(code==404){response.Dispose();continue;}
     error=NetworkMessage(e,"Portada");
     if(e.Status==WebExceptionStatus.Timeout||code>=500)continue;
     return new Lookup{Status=error};
    }catch(ArgumentException){error="Portada: imagen no válida";}
    catch(InvalidDataException){error="Portada: respuesta inválida";}
   }
   return new Lookup{Status=error};
  }
 }
 static class SpotifyWindow {
  static readonly Dictionary<string,string[]> Ids = new Dictionary<string,string[]> {
   {"spotify_play",new[]{"control-button-playpause","play-pause-button","playpause-button"}},
   {"spotify_next",new[]{"control-button-skip-forward","next-track-button"}},
   {"spotify_prev",new[]{"control-button-skip-back","previous-track-button"}},
   {"spotify_shuffle",new[]{"control-button-shuffle","shuffle-button"}},
   {"spotify_repeat",new[]{"control-button-repeat","repeat-button"}}
  };
  static readonly Dictionary<string,string[]> Names = new Dictionary<string,string[]> {
   {"spotify_play",new[]{"play","pause","play/pause","play / pause","reproducir","pausar","pausa","reproducir/pausar","reproducir / pausar"}},
   {"spotify_next",new[]{"next","next track","skip next","siguiente","siguiente cancion","siguiente pista"}},
   {"spotify_prev",new[]{"previous","previous track","skip previous","anterior","cancion anterior","pista anterior"}},
   {"spotify_shuffle",new[]{"shuffle","enable shuffle","disable shuffle","enable smart shuffle","disable smart shuffle","turn on shuffle","turn off shuffle","aleatorio","activar aleatorio","desactivar aleatorio","activar reproduccion aleatoria","desactivar reproduccion aleatoria","activar smart shuffle","desactivar smart shuffle","activar modo aleatorio","desactivar modo aleatorio","reproduccion aleatoria"}},
   {"spotify_repeat",new[]{"repeat","enable repeat","disable repeat","enable repeat one","disable repeat one","repeat one","turn on repeat","turn off repeat","repetir","activar repetir","desactivar repetir","activar repeticion","desactivar repeticion","activar repetir una vez","repetir una vez","repetir cancion","activar repetir cancion","desactivar repetir cancion"}}
  };
  internal static string Normalize(string text) {
   if (String.IsNullOrWhiteSpace(text)) return "";
   return new string(text.Trim().Normalize(NormalizationForm.FormD).Where(ch => CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark).ToArray()).Normalize(NormalizationForm.FormC).ToLowerInvariant();
  }
  internal static bool MatchesId(string action, string id) {
   string[] values; return Ids.TryGetValue(action,out values) && values.Contains(Normalize(id));
  }
  internal static bool MatchesName(string action, string name) {
   string[] values; return Names.TryGetValue(action,out values) && values.Contains(Normalize(name));
  }
  internal static T Choose<T>(IEnumerable<T> candidates, string action, Func<T,string> id, Func<T,string> name) where T : class {
   var identified=candidates.Where(b=>MatchesId(action,id(b))).Take(2).ToList();
   if(identified.Count>0)return identified.Count==1?identified[0]:null;
   var named=candidates.Where(b=>MatchesName(action,name(b))).Take(2).ToList();
   return named.Count==1?named[0]:null;
  }
  static string WindowName(AutomationElement button) { return button.Current.Name; }
  static string WindowId(AutomationElement button) { return button.Current.AutomationId; }
  static bool Same(AutomationElement a,AutomationElement b) {
   return a!=null && b!=null && a.GetRuntimeId().SequenceEqual(b.GetRuntimeId());
  }
  static List<AutomationElement> Parents(AutomationElement from,AutomationElement root) {
   var list=new List<AutomationElement>();
   var cursor=from;
   for(int i=0;i<20 && cursor!=null && !Same(cursor,root);i++){
    list.Add(cursor);cursor=TreeWalker.RawViewWalker.GetParent(cursor);
   }
   return list;
  }
  static List<AutomationElement> Buttons(AutomationElement scope,HashSet<int> spotifyPids) {
   return scope.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button))
    .Cast<AutomationElement>().Where(button=>spotifyPids.Contains(button.Current.ProcessId)).ToList();
  }
  static AutomationElement FindPlayerButton(AutomationElement root,HashSet<int> spotifyPids,string action) {
   var buttons=Buttons(root,spotifyPids);
   // A stable, exact control ID is sufficient; otherwise require the
   // shared playback control group to reject playlist/card Play buttons.
   var exact=buttons.Where(b=>MatchesId(action,WindowId(b))).Take(2).ToList();
   if(exact.Count>0)return exact.Count==1?exact[0]:null;
   var prev=Choose(buttons,"spotify_prev",WindowId,WindowName);
   var next=Choose(buttons,"spotify_next",WindowId,WindowName);
   if(prev==null||next==null||Same(prev,next))return null;
   var prevParents=Parents(prev,root);
   var nextParents=Parents(next,root);
   foreach(var group in prevParents.Where(a=>nextParents.Any(b=>Same(a,b)))){
    var inGroup=Buttons(group,spotifyPids);
    // Verify it is the transport bar, not an unrelated next/previous set.
    // Broader ancestors may contain shuffle/repeat next to the central group.
    if(Choose(inGroup,"spotify_play",WindowId,WindowName)==null)continue;
    var selected=Choose(inGroup,action,WindowId,WindowName);
    if(selected!=null)return selected;
   }
   return null;
  }
  static readonly object clockGate=new object();
  static Thread clockWorker;
  internal static long? ParseClock(string text){
   if(String.IsNullOrWhiteSpace(text))return null;
   var m=System.Text.RegularExpressions.Regex.Match(text.Trim(),@"^(\d{1,3}):([0-5]\d)(?::([0-5]\d))?$");
   if(!m.Success)return null;
   long first=Int64.Parse(m.Groups[1].Value,CultureInfo.InvariantCulture),second=Int64.Parse(m.Groups[2].Value,CultureInfo.InvariantCulture);
   long total=m.Groups[3].Success?first*3600+second*60+Int64.Parse(m.Groups[3].Value,CultureInfo.InvariantCulture):first*60+second;
   return total<=14400?(long?)(total*1000):null;
  }
  static long? ReadTime(AutomationElement root,string id,HashSet<int> pids){
   var matches=root.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.AutomationIdProperty,id)).Cast<AutomationElement>().Where(x=>pids.Contains(x.Current.ProcessId)).Take(2).ToArray();
   if(matches.Length!=1)return null;
   var v=ParseClock(matches[0].Current.Name);
   if(v.HasValue)return v;
   object pattern;
   if(matches[0].TryGetCurrentPattern(ValuePattern.Pattern,out pattern))return ParseClock(((ValuePattern)pattern).Current.Value);
   return null;
  }
  internal static SpotifyTrack TryClock(IntPtr hwnd,string caption){
   if(hwnd==IntPtr.Zero||String.IsNullOrEmpty(caption))return null;
   SpotifyTrack result=null;Thread worker;
   lock(clockGate){
    if(clockWorker!=null&&clockWorker.IsAlive)return null;
    worker=new Thread(()=>{
     try{
      var pids=new HashSet<int>();int session;using(var current=Process.GetCurrentProcess())session=current.SessionId;
      foreach(var p in Process.GetProcessesByName("Spotify"))using(p){try{if(!p.HasExited&&p.SessionId==session)pids.Add(p.Id);}catch(InvalidOperationException){}}
      var root=AutomationElement.FromHandle(hwnd);if(root==null||!pids.Contains(root.Current.ProcessId))return;
      using(var proc=Process.GetProcessById(root.Current.ProcessId)){
       if(proc.MainWindowTitle!=caption)return;
       var pos=ReadTime(root,"playback-position",pids);var dur=ReadTime(root,"playback-duration",pids);
       if(!pos.HasValue||!dur.HasValue||dur.Value<=0||pos.Value>dur.Value)return;
       var button=FindPlayerButton(root,pids,"spotify_play");if(button==null)return;
       string name=Normalize(WindowName(button));
       bool? playing=new[]{"pause","pausar","pausa"}.Contains(name)?(bool?)true:new[]{"play","reproducir"}.Contains(name)?(bool?)false:null;
       proc.Refresh();if(!playing.HasValue||proc.MainWindowTitle!=caption)return;
       result=new SpotifyTrack{positionMs=pos,durationMs=dur,playing=playing,rate=1,timelineSource="spotify-window",SampledUtc=DateTime.UtcNow};
      }
     }catch{}
    });
    worker.IsBackground=true;worker.SetApartmentState(ApartmentState.MTA);clockWorker=worker;worker.Start();
   }
   return worker.Join(1100)?result:null;
  }
  static readonly object gate=new object();
  static Thread activeWorker;
  internal static void Run(string action,string sessionDiagnostic) {
   if(!Ids.ContainsKey(action))throw new InvalidOperationException("Control de Spotify no admitido.");
   Exception failure=null; bool abandoned=false;
   Thread worker;
   lock(gate){
    if(activeWorker!=null&&activeWorker.IsAlive)throw new InvalidOperationException("Spotify sigue respondiendo a la acción anterior; espera antes de repetir.");
    worker=new Thread(()=>{
     try { Invoke(action,()=>{lock(gate)return !abandoned;}); }
     catch(Exception e){failure=e;}
    });
    worker.IsBackground=true;worker.SetApartmentState(ApartmentState.MTA);
    activeWorker=worker;worker.Start();
   }
   if(!worker.Join(5500)){
    lock(gate)abandoned=true;
    throw new TimeoutException("Spotify tardó en responder. Se canceló la búsqueda de controles; si ya recibió la orden, comprueba su estado antes de repetir.");
   }
   if(failure!=null)throw new InvalidOperationException(failure.Message+" No se enviaron controles a Chrome. "+sessionDiagnostic);
  }
  static void Invoke(string action,Func<bool> canInvoke) {
   var spotifyPids=new HashSet<int>();
   var windows=new HashSet<IntPtr>();
   int session;using(var current=Process.GetCurrentProcess())session=current.SessionId;
   foreach(var p in Process.GetProcessesByName("Spotify")){
    using(p){try{if(p.SessionId!=session||p.HasExited)continue;spotifyPids.Add(p.Id);var hwnd=p.MainWindowHandle;if(hwnd!=IntPtr.Zero)windows.Add(hwnd);}catch(InvalidOperationException){} }
   }
   if(spotifyPids.Count==0)throw new InvalidOperationException("Abre la aplicación Spotify de escritorio y reproduce una canción en esta PC.");
   if(windows.Count==0)throw new InvalidOperationException("Spotify se está ejecutando pero no tiene una ventana accesible. Abre su ventana desde la barra de tareas y déjala abierta detrás de tus otras aplicaciones.");
   var matching=new List<AutomationElement>();
   foreach(var hwnd in windows){
    if(!canInvoke())return;
    var root=AutomationElement.FromHandle(hwnd);
    if(root==null||!spotifyPids.Contains(root.Current.ProcessId))continue;
    var button=FindPlayerButton(root,spotifyPids,action);
    if(button!=null&&!matching.Any(other=>Same(other,button)))matching.Add(button);
   }
   if(matching.Count!=1)throw new InvalidOperationException("Spotify está abierto, pero no pude identificar un único botón accesible de reproducción. Abre su ventana (no la minimices), inicia una canción y comprueba que su interfaz esté visible. Si aparece la opción Mostrar superposición de escritorio al usar teclas multimedia en Ajustes de Spotify, actívala y reinicia Spotify.");
   var selected=matching[0];
   if(!spotifyPids.Contains(selected.Current.ProcessId)||!selected.Current.IsEnabled)throw new InvalidOperationException("El control de Spotify no está disponible.");
   object pattern;
   if(selected.TryGetCurrentPattern(InvokePattern.Pattern,out pattern)){
    if(canInvoke())((InvokePattern)pattern).Invoke();
   }else if((action=="spotify_shuffle"||action=="spotify_repeat")&&selected.TryGetCurrentPattern(TogglePattern.Pattern,out pattern)){
    if(canInvoke())((TogglePattern)pattern).Toggle();
   }else throw new InvalidOperationException("Spotify no permite activar este botón mediante accesibilidad.");
  }
 }
 static class Audio {
  [ComImport,Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Enumerator {}
  [ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IEnum {void EnumAudioEndpoints(int flow,uint state,out IntPtr devices);void GetDefaultAudioEndpoint(int flow,int role,out IDevice device);}
  [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IDevice {void Activate(ref Guid iid,uint clsctx,IntPtr activation,[MarshalAs(UnmanagedType.IUnknown)]out object endpoint);}
  [ComImport,Guid("5CDF2C82-841E-4546-9722-0CF74078229A"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IVolume {
   void RegisterControlChangeNotify(IntPtr p);void UnregisterControlChangeNotify(IntPtr p);void GetChannelCount(out uint c);void SetMasterVolumeLevel(float level,ref Guid g);void SetMasterVolumeLevelScalar(float level,ref Guid g);void GetMasterVolumeLevel(out float level);void GetMasterVolumeLevelScalar(out float level);void SetChannelVolumeLevel(uint c,float level,ref Guid g);void SetChannelVolumeLevelScalar(uint c,float level,ref Guid g);void GetChannelVolumeLevel(uint c,out float level);void GetChannelVolumeLevelScalar(uint c,out float level);void SetMute([MarshalAs(UnmanagedType.Bool)]bool mute,ref Guid context);void GetMute([MarshalAs(UnmanagedType.Bool)]out bool mute);
  }
  public static void Toggle(){IEnum en=null;IDevice device=null;object endpoint=null;try{en=(IEnum)new Enumerator();en.GetDefaultAudioEndpoint(1,0,out device);Guid g=typeof(IVolume).GUID;device.Activate(ref g,23,IntPtr.Zero,out endpoint);var vol=(IVolume)endpoint;bool muted;vol.GetMute(out muted);Guid empty=Guid.Empty;vol.SetMute(!muted,ref empty);}catch{throw new Exception("No se pudo cambiar el micrófono predeterminado.");}finally{if(endpoint!=null)Marshal.ReleaseComObject(endpoint);if(device!=null)Marshal.ReleaseComObject(device);if(en!=null)Marshal.ReleaseComObject(en);}}
 }
 sealed class Metrics : IDisposable {
  [StructLayout(LayoutKind.Sequential)] struct MemoryStatus{public uint length,load;public ulong total,available,totalPage,availablePage,totalVirtual,availableVirtual,availableExtended;}
  [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
  [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle,out long kernel,out long user);
  volatile bool stopped; readonly object sync=new object(); int? cpu,ram,gpu;long prevIdle,prevTotal;
  public object Snapshot(){lock(sync)return new{cpu=cpu,ram=ram,gpu=gpu};}
  public void Start(){new Thread(()=>{int cycle=0;while(!stopped){try{Sample(cycle++%2==0);}catch{}for(int i=0;i<30&&!stopped;i++)Thread.Sleep(100);}}){IsBackground=true}.Start();}
  void Sample(bool checkGpu){long idle,kernel,user;int? c=null,r=null,g=null;if(GetSystemTimes(out idle,out kernel,out user)){long total=kernel+user;if(prevTotal!=0&&total>prevTotal)c=(int)Math.Max(0,Math.Min(100,100.0*(1.0-(double)(idle-prevIdle)/(total-prevTotal))));prevTotal=total;prevIdle=idle;}var ms=new MemoryStatus{length=(uint)Marshal.SizeOf(typeof(MemoryStatus))};if(GlobalMemoryStatusEx(ref ms))r=(int)ms.load;if(checkGpu)g=Gpu();lock(sync){cpu=c;ram=r;if(checkGpu)gpu=g;}}
  static int? Gpu(){try{string exe=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),"nvidia-smi.exe");if(!File.Exists(exe))exe=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"NVIDIA Corporation","NVSMI","nvidia-smi.exe");if(!File.Exists(exe))return null;using(var p=new Process()){p.StartInfo=new ProcessStartInfo(exe,"--query-gpu=temperature.gpu --format=csv,noheader,nounits"){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true};p.Start();if(!p.WaitForExit(2500)){p.Kill();return null;}string line=p.StandardOutput.ReadLine();int n;if(Int32.TryParse(line,out n)&&n>=0&&n<130)return n;}}catch{}return null;}
  public void Dispose(){stopped=true;}
 }
}
