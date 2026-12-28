using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
namespace EchoDesk {
 internal sealed class DesktopWindow : Form {
  readonly Server server; readonly Panel fallback; readonly Label detail,reason; readonly Timer timer; WebView2 view; bool quitting;
  internal DesktopWindow(Server s,Icon icon) {
   server=s;Text="EchoDesk · Centro de control";Icon=icon;StartPosition=FormStartPosition.CenterScreen;Size=new Size(1180,830);MinimumSize=new Size(680,520);BackColor=Color.FromArgb(11,16,24);
   fallback=new Panel{Dock=DockStyle.Fill,BackColor=BackColor,Padding=new Padding(30)};
   var layout=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,AutoScroll=true};
   var title=new Label{Text="EchoDesk",ForeColor=Color.White,Font=new Font("Segoe UI",25,FontStyle.Bold),AutoSize=true};
   reason=new Label{Text="Iniciando el centro de control…",ForeColor=Color.FromArgb(125,215,225),Font=new Font("Segoe UI",12),AutoSize=true};
   detail=new Label{Text=server.Info(),ForeColor=Color.Gainsboro,Font=new Font("Segoe UI",12),AutoSize=true,MaximumSize=new Size(610,0),Margin=new Padding(3,20,3,12)};
   var retry=new Button{Text="Instalar WebView2 Runtime",AutoSize=true,FlatStyle=FlatStyle.Flat,ForeColor=Color.White};retry.Click+=(o,e)=>External("https://developer.microsoft.com/microsoft-edge/webview2/");
   var browser=new Button{Text="Abrir panel en navegador (alternativo)",AutoSize=true,FlatStyle=FlatStyle.Flat,ForeColor=Color.White};browser.Click+=(o,e)=>External(server.LocalUrl);
   var copy=new Button{Text="Copiar direcciones y PIN",AutoSize=true,FlatStyle=FlatStyle.Flat,ForeColor=Color.White};copy.Click+=(o,e)=>{try{Clipboard.SetText(server.Info());}catch{}};
   layout.Controls.AddRange(new Control[]{title,reason,detail,copy,retry,browser});fallback.Controls.Add(layout);Controls.Add(fallback);
   timer=new Timer{Interval=4000};timer.Tick+=(o,e)=>{if(fallback.Visible)detail.Text=server.Info();};timer.Start();
   Shown+=async(o,e)=>await Init();FormClosing+=(o,e)=>{if(!quitting&&e.CloseReason==CloseReason.UserClosing){e.Cancel=true;Hide();}};
  }
  static void External(string url){try{Process.Start(new ProcessStartInfo(url){UseShellExecute=true});}catch{}}
  bool Local(string url){Uri a,b;return Uri.TryCreate(url,UriKind.Absolute,out a)&&Uri.TryCreate(server.LocalUrl,UriKind.Absolute,out b)&&a.Scheme=="http"&&a.Host==b.Host&&a.Port==b.Port&&a.UserInfo=="";}
  async System.Threading.Tasks.Task Init(){
   try{
    CoreWebView2Environment.GetAvailableBrowserVersionString();
    view=new WebView2{Dock=DockStyle.Fill,Visible=false,DefaultBackgroundColor=BackColor};
    Controls.Add(view);
    var environment=await CoreWebView2Environment.CreateAsync(null,Path.Combine(Server.Dir,"webview"),null);
    await view.EnsureCoreWebView2Async(environment);
    if(IsDisposed||quitting)return;
    var web=view.CoreWebView2;web.Settings.AreHostObjectsAllowed=false;web.Settings.IsWebMessageEnabled=false;web.Settings.AreDevToolsEnabled=false;web.Settings.IsPasswordAutosaveEnabled=false;web.Settings.IsGeneralAutofillEnabled=false;
    web.NavigationStarting+=(o,e)=>{if(!Local(e.Uri))e.Cancel=true;};
    web.NewWindowRequested+=(o,e)=>{e.Handled=true;Uri target;if(e.IsUserInitiated&&Uri.TryCreate(e.Uri,UriKind.Absolute,out target)&&target.Scheme=="https")External(target.AbsoluteUri);};
    web.NavigationCompleted+=(o,e)=>{if(e.IsSuccess){fallback.Hide();view.Show();view.BringToFront();}else reason.Text="No se pudo abrir el panel local. Puedes copiar la dirección o usar el modo alternativo.";};
    web.ProcessFailed+=(o,e)=>{if(!IsDisposed&&!quitting){view.Hide();fallback.Show();fallback.BringToFront();reason.Text="El visor se cerró. Sal de EchoDesk y vuelve a abrirlo."; }};
    web.Navigate(server.LocalUrl);
   }catch(Exception){if(!IsDisposed&&!quitting){reason.Text="WebView2 no está disponible. Instala el Runtime oficial y vuelve a abrir EchoDesk.";if(view!=null)view.Hide();fallback.Show();fallback.BringToFront();}}
  }
  internal void Quit(){quitting=true;timer.Stop();timer.Dispose();Close();}
 }
}
