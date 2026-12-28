using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading;
using Windows.Foundation;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using Windows.Devices.Power;
using Windows.System.Power;
using Windows.Gaming.Input;
using Windows.Storage.Streams;

namespace EchoDesk {
 // Read-only telemetry, cached on a single low-priority background thread.
 // Identifiers and Bluetooth addresses never leave this class.
 internal sealed class BatteryHub : IDisposable {
  internal sealed class Entry {
   public string name {get;set;} public string kind {get;set;}
   public int? percent {get;set;} public string status {get;set;}
   public string source {get;set;} public bool? charging {get;set;}
  }
  internal sealed class State {
   public string computer {get;set;} public string model {get;set;}
   public string power {get;set;} public bool? internalBattery {get;set;}
   public Entry system {get;set;} public Entry[] devices {get;set;}
   public bool loading {get;set;} public bool stale {get;set;} public string notice {get;set;}
   public int age {get;set;}
  }
  sealed class Found {
   internal string key,name,kind,id; internal bool le; internal Guid container;
   internal int? percent; internal string source;
  }
  readonly object gate=new object(); volatile bool stopped; Thread worker;
  string computer="unknown",model=""; Power lastPower; Entry[] devices=new Entry[0];
  DateTime lastDevices=DateTime.MinValue; string notice="Consultando dispositivos…"; bool completed;
  internal void Start(){
   if(worker!=null)return;
   worker=new Thread(Loop){IsBackground=true,Priority=ThreadPriority.BelowNormal};
   worker.SetApartmentState(ApartmentState.MTA);worker.Start();
  }
  internal void Dispose(){stopped=true;}
  void IDisposable.Dispose(){Dispose();}
  internal State Snapshot(){
   lock(gate){
    int age=lastDevices==DateTime.MinValue?0:(int)Math.Min(86400,Math.Max(0,(DateTime.UtcNow-lastDevices).TotalSeconds));
    bool stale=completed&&age>90;
    return new State{computer=computer,model=model,power=lastPower==null?"unknown":lastPower.ac,
     internalBattery=lastPower==null?null:lastPower.present,system=lastPower==null?null:ToSystem(lastPower,computer),
     devices=stale?new Entry[0]:devices,loading=!completed,stale=stale,age=age,
     notice=stale?"La lectura de periféricos se ha retrasado.":notice};
   }
  }
  void Loop(){
   string kind="unknown",machine="";
   try{ComputerInfo(out kind,out machine);}catch{}
   lock(gate){computer=kind;model=machine;}
   int tick=0;
   while(!stopped){
    try{var power=ReadPower();lock(gate)lastPower=power;}catch{}
    if(tick++%3==0){
     try{
      bool partial;var entries=ReadDevices(out partial);
      lock(gate){devices=entries;lastDevices=DateTime.UtcNow;completed=true;notice=partial?"Algunos datos de Bluetooth no están disponibles.":"";}
     }catch{
      lock(gate){devices=new Entry[0];lastDevices=DateTime.UtcNow;completed=true;notice="Windows no devolvió datos de periféricos.";}
     }
    }
    for(int i=0;i<100&&!stopped;i++)Thread.Sleep(100);
   }
  }
  internal static string Classify(int pcType,IEnumerable<int> chassis){
   var codes=(chassis??new int[0]).ToArray();
   if(codes.Any(n=>n==8||n==9||n==10||n==11||n==14||n==30||n==31||n==32))return "laptop";
   if(pcType==2||pcType==8)return "laptop";
   if(pcType==1||pcType==3||pcType==4||pcType==5||pcType==6||pcType==7||
      codes.Any(n=>n==3||n==4||n==5||n==6||n==7||n==13||n==15||n==16||n==17||n==23||n==24||n==35||n==36))return "desktop";
   return "unknown";
  }
  static void ComputerInfo(out string kind,out string model){
   int pc=0;var chassis=new List<int>();model="";
   try{
    using(var query=new ManagementObjectSearcher(new ManagementScope("root\\CIMV2"),new ObjectQuery("SELECT PCSystemTypeEx, PCSystemType, Manufacturer, Model FROM Win32_ComputerSystem"),new EnumerationOptions{Timeout=TimeSpan.FromSeconds(3),ReturnImmediately=true}))
    using(var results=query.Get())foreach(ManagementObject x in results)using(x){
     int.TryParse(Convert.ToString(x["PCSystemTypeEx"]),out pc);if(pc==0)int.TryParse(Convert.ToString(x["PCSystemType"]),out pc);
     model=Clean(Convert.ToString(x["Model"]));var maker=Clean(Convert.ToString(x["Manufacturer"]));
     if(model!=""&&maker!=""&&model.IndexOf(maker,StringComparison.OrdinalIgnoreCase)<0)model=Clean(maker+" "+model);
     break;
    }
   }catch{}
   try{
    using(var query=new ManagementObjectSearcher(new ManagementScope("root\\CIMV2"),new ObjectQuery("SELECT ChassisTypes FROM Win32_SystemEnclosure"),new EnumerationOptions{Timeout=TimeSpan.FromSeconds(3),ReturnImmediately=true}))
    using(var results=query.Get())foreach(ManagementObject x in results)using(x){var a=x["ChassisTypes"] as Array;if(a!=null)foreach(object n in a){int v;if(Int32.TryParse(Convert.ToString(n),out v))chassis.Add(v);}}
   }catch{}
   kind=Classify(pc,chassis);
   if(model.IndexOf("To Be Filled",StringComparison.OrdinalIgnoreCase)>=0||model.IndexOf("System Product Name",StringComparison.OrdinalIgnoreCase)>=0||model.IndexOf("Default string",StringComparison.OrdinalIgnoreCase)>=0)model="";
  }
  sealed class Power { internal bool? present; internal int? percent; internal string ac; internal bool? charging; }
  [StructLayout(LayoutKind.Sequential)] struct SYSTEM_POWER_STATUS { public byte ac,flags,percent,system;public uint life,full; }
  [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS p);
  internal static int? Percent(object v){
   if(v==null||v is bool||v is string||!(v is byte||v is sbyte||v is short||v is ushort||v is int||v is uint||v is long||v is ulong||v is float||v is double||v is decimal))return null;
   try{double d=Convert.ToDouble(v,System.Globalization.CultureInfo.InvariantCulture);return d>=0&&d<=100&&Math.Truncate(d)==d?(int?)d:null;}catch{return null;}
  }
  internal static int? Capacity(int? remaining,int? full){
   if(!remaining.HasValue||!full.HasValue||full.Value<=0||remaining.Value<0||remaining.Value>full.Value)return null;
   return (int)Math.Round(100.0*remaining.Value/full.Value);
  }
  static Power FromPower(byte ac,byte flags,byte pct){
   bool? present=flags==255?(bool?)null:(flags&128)==0;
   int? value=present==false?null:Percent(pct);
   if(value.HasValue&&present==null)present=true;
   return new Power{present=present,percent=value,ac=ac==1?"ac":ac==0?"battery":"unknown",charging=flags==255||present!=true?(bool?)null:(flags&8)!=0};
  }
  internal static Entry SystemEntryForTest(string computer,byte ac,byte flags,byte pct){return ToSystem(FromPower(ac,flags,pct),computer);}
  static Power ReadPower(){SYSTEM_POWER_STATUS s;return GetSystemPowerStatus(out s)?FromPower(s.ac,s.flags,s.percent):new Power{ac="unknown"};}
  static Entry ToSystem(Power p,string kind){
   if(p.present!=true)return null;
   // A desktop with a reported battery may have a UPS; never call it a laptop.
   return new Entry{name=kind=="laptop"?"Batería del equipo":"Batería del sistema",kind=kind=="laptop"?"laptop":"power",
    percent=p.percent,charging=p.charging,status=p.charging==true?"Cargando":p.ac=="ac"?"Conectado a corriente":p.ac=="battery"?"En batería":"Estado no disponible",source="Windows"};
  }
  static string Clean(string text){return new string((text??"").Where(c=>!Char.IsControl(c)).Take(120).ToArray()).Trim();}
  internal static string Category(string name,IEnumerable<string> categories){
   string v=(name+" "+String.Join(" ",categories??new string[0])).ToLowerInvariant();
   if(v.Contains("buds")||v.Contains("airpods")||v.Contains("earbud")||v.Contains("auricular")||v.Contains("headset")||v.Contains("headphone")||v.Contains("audio."))return "headphones";
   if(v.Contains("mouse")||v.Contains("ratón")||v.Contains("raton"))return "mouse";
   if(v.Contains("keyboard")||v.Contains("teclado"))return "keyboard";
   if(v.Contains("controller")||v.Contains("dualshock")||v.Contains("dualsense")||v.Contains("gamepad")||v.Contains("mando")||v.Contains("xbox")||v.Contains("joystick"))return "controller";
   if(v.Contains("watch")||v.Contains("reloj"))return "watch";
   if(v.Contains("phone")||v.Contains("teléfono")||v.Contains("iphone"))return "phone";
   return "bluetooth";
  }
  static T Wait<T>(IAsyncOperation<T> op,int timeout){
   var sw=Stopwatch.StartNew();
   while(op.Status==AsyncStatus.Started&&sw.ElapsedMilliseconds<timeout)Thread.Sleep(20);
   if(op.Status==AsyncStatus.Completed)return op.GetResults();
   if(op.Status==AsyncStatus.Started)try{op.Cancel();}catch{}
   throw new InvalidOperationException("Lectura de dispositivo no disponible.");
  }
  static object Prop(DeviceInformation d,string key){object o;return d.Properties.TryGetValue(key,out o)?o:null;}
  const string ContainerProp="System.Devices.Aep.ContainerId",AddressProp="System.Devices.Aep.DeviceAddress",CategoryProp="System.Devices.Aep.Category",BatteryProp="System.Devices.BatteryLife";
  const string RawBatteryProp="{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2";
  static IEnumerable<Found> QueryBluetooth(bool le){
   string selector=le?BluetoothLEDevice.GetDeviceSelectorFromConnectionStatus(BluetoothConnectionStatus.Connected):BluetoothDevice.GetDeviceSelectorFromConnectionStatus(BluetoothConnectionStatus.Connected);
   var basic=new[]{ContainerProp,AddressProp,CategoryProp,"System.Devices.Aep.IsConnected"};
   DeviceInformationCollection found;
   try{found=Wait(DeviceInformation.FindAllAsync(selector,basic.Concat(new[]{BatteryProp,RawBatteryProp}),DeviceInformationKind.AssociationEndpoint),3500);}
   catch{found=Wait(DeviceInformation.FindAllAsync(selector,basic,DeviceInformationKind.AssociationEndpoint),3500);}
   var rows=new List<Found>();
   foreach(var d in found.Take(32)){
    // The AQS selector is connected-only; also reject an explicitly disconnected endpoint.
    if(Prop(d,"System.Devices.Aep.IsConnected") is bool&&!(bool)Prop(d,"System.Devices.Aep.IsConnected"))continue;
    string name=Clean(d.Name);if(name=="")continue;
    Guid container=Guid.Empty;var raw=Prop(d,ContainerProp);if(raw is Guid)container=(Guid)raw;else Guid.TryParse(Convert.ToString(raw),out container);
    string address=Convert.ToString(Prop(d,AddressProp));string key=container!=Guid.Empty?"container:"+container.ToString("N"):!String.IsNullOrEmpty(address)?"address:"+address.Replace(":","").Replace("-","").ToLowerInvariant():"id:"+d.Id;
    int? pct=Percent(Prop(d,BatteryProp))??Percent(Prop(d,RawBatteryProp));
    rows.Add(new Found{key=key,name=name,kind=Category(name,Prop(d,CategoryProp) as IEnumerable<string>),container=container,id=d.Id,le=le,percent=pct,source=pct.HasValue?"Windows · Bluetooth":""});
   }
   return rows;
  }
  static int? ReadGatt(Found f){
   if(!f.le)return null;
   try{
    using(var dev=Wait(BluetoothLEDevice.FromIdAsync(f.id),1200)){
     if(dev==null||dev.ConnectionStatus!=BluetoothConnectionStatus.Connected)return null;
     var services=Wait(dev.GetGattServicesForUuidAsync(GattServiceUuids.Battery,BluetoothCacheMode.Cached),1400);
     if(services.Status!=GattCommunicationStatus.Success)return null;
     var values=new List<int>();
     foreach(var svc in services.Services.Take(3))using(svc){
      try{
       var chars=Wait(svc.GetCharacteristicsForUuidAsync(GattCharacteristicUuids.BatteryLevel,BluetoothCacheMode.Cached),1200);
       if(chars.Status!=GattCommunicationStatus.Success)continue;
       foreach(var c in chars.Characteristics.Take(3)){
        if((c.CharacteristicProperties&GattCharacteristicProperties.Read)==0)continue;
        var value=Wait(c.ReadValueAsync(BluetoothCacheMode.Uncached),1200);
        if(value.Status!=GattCommunicationStatus.Success||value.Value==null||value.Value.Length!=1)continue;
        using(var reader=DataReader.FromBuffer(value.Value)){var p=Percent(reader.ReadByte());if(p.HasValue)values.Add(p.Value);}
       }
      }catch{}
     }
     // Do not invent left/right/case identities for ambiguous multiple battery services.
     return UniquePercent(values.Select(x=>(int?)x));
    }
   }catch{return null;}
  }
  internal static int? UniquePercent(IEnumerable<int?> values){
   var distinct=values.Where(x=>x.HasValue&&x.Value>=0&&x.Value<=100).Select(x=>x.Value).Distinct().Take(2).ToArray();
   return distinct.Length==1?(int?)distinct[0]:null;
  }
  static Entry[] ReadDevices(out bool partial){
   partial=false;var found=new List<Found>();
   try{found.AddRange(QueryBluetooth(false));}catch{partial=true;}
   try{found.AddRange(QueryBluetooth(true));}catch{partial=true;}
   var cached=PnPBattery(found.Select(x=>x.container).Where(x=>x!=Guid.Empty).Distinct().ToArray());
   var rows=new List<Entry>();var sw=Stopwatch.StartNew();
   foreach(var group in found.GroupBy(f=>f.key,StringComparer.OrdinalIgnoreCase).Take(32)){
    var f=group.OrderByDescending(x=>x.percent.HasValue).ThenByDescending(x=>x.name.Length).First();
    int? pct=UniquePercent(group.Select(x=>x.percent));string source=pct.HasValue?"Windows · Bluetooth":"Bluetooth";
    if(!pct.HasValue&&f.container!=Guid.Empty&&cached.ContainsKey(f.container)){pct=cached[f.container];if(pct.HasValue)source="Windows · Bluetooth";}
    if(!pct.HasValue&&sw.ElapsedMilliseconds<6500){
     var ble=group.FirstOrDefault(x=>x.le);if(ble!=null){pct=ReadGatt(ble);if(pct.HasValue)source="Bluetooth LE";}
    }
    rows.Add(new Entry{name=f.name,kind=f.kind,percent=pct,charging=null,status=pct.HasValue?"Conectado":"Batería no reportada",source=source});
   }
   try{
    foreach(var c in RawGameController.RawGameControllers.Take(16)){
     BatteryReport report=null;try{report=c.TryGetBatteryReport();}catch{}
     string name=Clean(c.DisplayName);if(name=="")name="Mando de juego";
     int? pct=report==null?null:Capacity(report.RemainingCapacityInMilliwattHours,report.FullChargeCapacityInMilliwattHours);
     bool? charging=report!=null&&report.Status==BatteryStatus.Charging?(bool?)true:report!=null&&report.Status==BatteryStatus.Discharging?(bool?)false:null;
     var matches=rows.Where(x=>x.kind=="controller"&&String.Equals(x.name,name,StringComparison.OrdinalIgnoreCase)).ToArray();
     if(matches.Length==1){var item=matches[0];if(pct.HasValue&&!item.percent.HasValue){item.percent=pct;item.source="Windows · mando";item.status="Conectado";}if(charging.HasValue){item.charging=charging;if(charging.Value)item.status="Cargando";}continue;}
     rows.Add(new Entry{name=name,kind="controller",percent=pct,charging=charging,status=charging==true?"Cargando":pct.HasValue?"Conectado":"Batería no reportada",source="Windows · mando"});
    }
   }catch{}
   return rows.OrderByDescending(x=>x.percent.HasValue).ThenBy(x=>x.name,StringComparer.OrdinalIgnoreCase).Take(32).ToArray();
  }
  // Match Windows' cached battery bytes only to a CURRENTLY connected endpoint container.
  // Unrelated, disconnected and stored/phantom devices are never exposed.
  [StructLayout(LayoutKind.Sequential)] struct DEVPROPKEY{public Guid fmtid;public uint pid;}
  static Dictionary<Guid,int?> PnPBattery(Guid[] wanted){
   var results=new Dictionary<Guid,List<int?>>();
   if(wanted.Length==0)return new Dictionary<Guid,int?>();
   try{
    var filter=new HashSet<Guid>(wanted);
    var key=new DEVPROPKEY{fmtid=new Guid("104EA319-6EE2-4701-BD47-8DDBF425BBE5"),pid=2};
    var container=new DEVPROPKEY{fmtid=new Guid("8C7ED206-3F8A-4827-B3AB-AE9E1FAEFC6C"),pid=2};
    foreach(string enumerator in new[]{"BTHENUM","BTHLE","HID","BTHHFENUM"}){
     uint n;if(CM_Get_Device_ID_List_SizeW(out n,enumerator,0x101)!=0||n<2||n>262144)continue;
     var ids=new char[n];if(CM_Get_Device_ID_ListW(enumerator,ids,n,0x101)!=0)continue;
     foreach(string id in new string(ids).Split(new[]{'\0'},StringSplitOptions.RemoveEmptyEntries).Take(1024)){
      uint node;if(CM_Locate_DevNodeW(out node,id,0)!=0)continue;
      uint size=1,type;byte[] b=new byte[1];
      if(CM_Get_DevNode_PropertyW(node,ref key,out type,b,ref size,0)!=0||size!=1||type!=3||b[0]>100)continue;
      uint cs=16;var data=new byte[16];if(CM_Get_DevNode_PropertyW(node,ref container,out type,data,ref cs,0)!=0||cs!=16||type!=13)continue;
      var g=new Guid(data);if(!filter.Contains(g))continue;
      List<int?> values;if(!results.TryGetValue(g,out values))results[g]=values=new List<int?>();values.Add(b[0]);
     }
    }
   }catch{}
   return results.ToDictionary(x=>x.Key,x=>UniquePercent(x.Value));
  }
  [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)] static extern uint CM_Get_Device_ID_List_SizeW(out uint len,string filter,uint flags);
  [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)] static extern uint CM_Get_Device_ID_ListW(string filter,[Out]char[] buffer,uint count,uint flags);
  [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)] static extern uint CM_Locate_DevNodeW(out uint node,string id,uint flags);
  [DllImport("cfgmgr32.dll")] static extern uint CM_Get_DevNode_PropertyW(uint device,ref DEVPROPKEY key,out uint type,[Out]byte[] buffer,ref uint size,uint flags);
 }
}
