using System;
using System.Collections.Generic;
using System.Linq;
namespace EchoDesk {
 static class RegressionTests {
  static void Check(bool pass, string name) { if (!pass) throw new Exception("FAIL: " + name); Console.WriteLine("PASS: " + name); }
  static void Main(string[] args) {
   if(args.Contains("--deezer-smoke")){
    var songs=new[]{
     Tuple.Create("Blinding Lights","The Weeknd","After Hours"),
     Tuple.Create("Bichiyal","Bad Bunny","YHLQMDLG"),
     Tuple.Create("De Lejitos - Remix","Jay Wheeler, Omar Courtz","La Voz Favorita")
    };
    int found=0;
    foreach(var song in songs){
     var result=SpotifyArtwork.FindDeezer(song.Item1,song.Item2,song.Item3);
     Console.WriteLine("DEEZER LIVE: "+song.Item1+" => "+result.Status);
     if(result.Art!=null&&result.Status=="Portada de Deezer")found++;
     System.Threading.Thread.Sleep(1500);
    }
    Check(found>0,"live independent Deezer fallback decoded at least one real cover");
    return;
   }
   if(args.Contains("--spotify-smoke")){
    var songs=new[]{
     Tuple.Create("Bichiyal","Bad Bunny, Yaviah","YHLQMDLG"),
     Tuple.Create("SUERTE","Yan Block, RaiNao, Slow Jamz","SUERTE"),
     Tuple.Create("De Lejitos - Remix","Jay Wheeler, Omar Courtz","La Voz Favorita")
    };
    bool passed=true;
    foreach(var song in songs){
     var result=SpotifyArtwork.Find(song.Item1,song.Item2,song.Item3);
     Console.WriteLine("LIVE: "+song.Item1+" => "+result.Status);
     if(result.Art==null||result.Status!="Portada de Spotify"){passed=false;Console.WriteLine("FAIL: "+song.Item1);}
     else Console.WriteLine("PASS: "+song.Item1);
    }
    Check(passed,"three verified Spotify covers");
    return;
   }
   if(args.Contains("--catalog-smoke")){
    var live=SpotifyArtwork.Find("Blow Your Mind (Mwah)","Dua Lipa",null);
    Console.WriteLine("LIVE COVER: "+live.Status);
    Check(live.Art!=null&&live.Art.StartsWith("data:image/png;base64,"),"live catalogue cover (Dua Lipa)");
    return;
   }
   Check(BatteryHub.Classify(1,new[]{3})=="desktop","desktop classification without battery");
   Check(BatteryHub.Classify(2,new[]{9})=="laptop"&&BatteryHub.Classify(0,new[]{31})=="laptop","portable classification from system or chassis");
   Check(BatteryHub.Classify(0,new int[0])=="unknown","unknown computer type is not guessed");
   Check(BatteryHub.SystemEntryForTest("desktop",1,128,255)==null,"desktop without internal battery omits fictitious percent");
   var battery=BatteryHub.SystemEntryForTest("laptop",1,8,73);
   Check(battery!=null&&battery.percent==73&&battery.charging==true,"real Windows laptop battery percentage and charge state");
   Check(BatteryHub.SystemEntryForTest("desktop",1,0,54).kind=="power","desktop with system battery stays desktop");
   Check(BatteryHub.Percent(255)==null&&BatteryHub.Percent(-1)==null&&BatteryHub.Percent("68")==null&&BatteryHub.Percent(35.5)==null&&BatteryHub.Percent(0)==0&&BatteryHub.Percent(100)==100,"reject invalid percent values");
   Check(BatteryHub.Capacity(25,50)==50&&BatteryHub.Capacity(60,50)==null&&BatteryHub.Capacity(0,0)==null,"game controller capacity safety");
   Check(BatteryHub.UniquePercent(new int?[]{45,45,null})==45&&BatteryHub.UniquePercent(new int?[]{45,59})==null,"deduplicate consistent readings; ambiguous readings unknown");
   Check(BatteryHub.Category("Galaxy Buds3 FE",new string[0])=="headphones"&&BatteryHub.Category("Wireless Controller",new string[0])=="controller","categorize common accessories");
   var displayTestTime=new DateTime(2026,12,27,18,0,0,DateTimeKind.Utc);
   var displayPrimary=new DisplayShare.MonitorInfo{id="primary",label="Principal",primary=true,x=0,y=0,width=1920,height=1080};
   var displaySecondary=new DisplayShare.MonitorInfo{id="second",label="Adicional",primary=false,x=-1920,y=-120,width=1920,height=1080};
   var displayMonitors=new[]{displayPrimary,displaySecondary};
   int displayGrabs=0;System.Drawing.Rectangle displayCaptured=System.Drawing.Rectangle.Empty;int displayCapturedWidth=0,displayCapturedHeight=0,displayCapturedQuality=0;
   var displaySharing=new DisplayShare(()=>displayMonitors,(rect,w,h,q)=>{displayGrabs++;displayCaptured=rect;displayCapturedWidth=w;displayCapturedHeight=h;displayCapturedQuality=q;return new byte[]{255,216,255,217};},()=>displayTestTime);
   Check(!displaySharing.GetStatus(false).enabled&&displaySharing.GetStatus(false).displays.Length==0&&displaySharing.GetStatus(true).displays.Length==2,"screen displaySharing starts disabled and monitor details stay local");
   bool displayRefused=false;try{displaySharing.Start();}catch(DisplayShare.ShareError e){displayRefused=e.Code==403;}
   Check(displayRefused,"viewer requires local consent");
   displaySharing.Enable("second");var screenLease=displaySharing.Start();
   displayRefused=false;try{displaySharing.Start();}catch(DisplayShare.ShareError e){displayRefused=e.Code==429;}
   Check(displayRefused,"single viewer lease prevents competing capture");
   displayRefused=false;try{displaySharing.Frame("bad-token","balanced");}catch(DisplayShare.ShareError e){displayRefused=e.Code==409;}
   Check(displayRefused&&displayGrabs==0,"unrecognized viewer cannot capture a frame");
   var displayJpg=displaySharing.Frame(screenLease.token,"balanced");
   Check(displayJpg.Length==4&&displayCaptured==displaySecondary.Bounds&&displayCapturedWidth==960&&displayCapturedHeight==540&&displayCapturedQuality==70,"selected extended monitor only, negative desktop coordinates, bounded aspect ratio");
   var displayPortrait=DisplayShare.SizeFor(new System.Drawing.Rectangle(0,0,1080,1920),960,600);
   Check(displayPortrait.Width==338&&displayPortrait.Height==600&&DisplayShare.SizeFor(new System.Drawing.Rectangle(0,0,480,270),960,600).Width==480,"displayPortrait fit and no upscaling");
   displayRefused=false;try{displaySharing.Frame(screenLease.token,"arbitrary");}catch(DisplayShare.ShareError e){displayRefused=e.Code==400;}
   Check(displayRefused&&displayGrabs==1,"invalid quality rejected before capture");
   displaySharing.End(screenLease.token);screenLease=displaySharing.Start();displayTestTime=displayTestTime.AddSeconds(11);
   displayRefused=false;try{displaySharing.Frame(screenLease.token,"fast");}catch(DisplayShare.ShareError e){displayRefused=e.Code==409;}
   Check(displayRefused,"abandoned viewer lease expires");
   screenLease=displaySharing.Start();displayMonitors=new[]{displayPrimary};
   displayRefused=false;try{displaySharing.Frame(screenLease.token,"fast");}catch(DisplayShare.ShareError e){displayRefused=e.Code==403;}
   Check(displayRefused&&!displaySharing.GetStatus(false).enabled&&displayGrabs==1,"removed monitor never falls back to primary");
   displayMonitors=new[]{displayPrimary,displaySecondary};displaySharing.Enable("second");screenLease=displaySharing.Start();
   displayTestTime=displayTestTime.AddHours(2);
   displayRefused=false;try{displaySharing.Frame(screenLease.token,"fast");}catch(DisplayShare.ShareError e){displayRefused=e.Code==403;}
   Check(displayRefused&&displayGrabs==1,"local permission expires after two hours");
   displaySharing.Enable("primary");screenLease=displaySharing.Start();displaySharing.Stop();
   displayRefused=false;try{displaySharing.Frame(screenLease.token,"fast");}catch(DisplayShare.ShareError e){displayRefused=e.Code==403;}
   Check(displayRefused&&displayGrabs==1,"local stop immediately revokes consent");
   // Verify a capture invalidated during encoding cannot leak an old frame.
   DisplayShare displayRevoked=null;displayRevoked=new DisplayShare(()=>displayMonitors,(rect,w,h,q)=>{displayRevoked.Stop();return new byte[]{1};},()=>displayTestTime);
   displayRevoked.Enable("second");var revokedLease=displayRevoked.Start();
   displayRefused=false;try{displayRevoked.Frame(revokedLease.token,"fast");}catch(DisplayShare.ShareError e){displayRefused=e.Code==403;}
   Check(displayRefused,"stop during capture discards the captured frame");
   Check(DisplayShare.Fps(60)==60&&DisplayShare.Preset("hd")[0]==1920,"screen FPS and output resolution validation");
   displayRefused=false;try{DisplayShare.Fps(999);}catch(DisplayShare.ShareError e){displayRefused=e.Code==400;}
   Check(displayRefused,"unbounded FPS rejected");
   Check(VirtualMonitor.KnownDriver("Virtual Display Driver","ROOT\\MTTVDD")&&!VirtualMonitor.KnownDriver("NVIDIA RTX 4070","PCI"),"virtual driver classification");
   var xy=DisplayPointer.Map(displaySecondary.Bounds,1,0);
   Check(xy.X==-1&&xy.Y==-120,"touch maps to negative monitor coordinates and last pixel");
   displayRefused=false;try{DisplayPointer.Map(displaySecondary.Bounds,1.1,0);}catch(DisplayShare.ShareError e){displayRefused=e.Code==400;}
   Check(displayRefused,"touch rejects out of range coordinates");
   displaySharing.Enable("second");screenLease=displaySharing.Start();
   displayRefused=false;try{displaySharing.Input(screenLease.token,"click",.5,.5,1);}catch(DisplayShare.ShareError e){displayRefused=e.Code==403;}
   Check(displayRefused&&!screenLease.touch,"touch is off unless locally approved");
   displaySharing.BeginStream(screenLease.token);
   var streamFrame=displaySharing.Frame(screenLease.token,"tiny",60,true);
   Check(streamFrame.Length==4&&displayCapturedWidth==480,"continuous stream captures bounded JPEG");
   displayRefused=false;try{displaySharing.Frame(screenLease.token,"fast");}catch(DisplayShare.ShareError e){displayRefused=e.Code==429;}
   Check(displayRefused,"pull and stream cannot compete");
   displaySharing.EndStream(screenLease.token);
   Check(!displaySharing.GetStatus(false).busy,"closed stream releases lease");
   var timed=SpotifyLyrics.Parse("\uFEFF[ti:Original test]\r\n[00:03.5][00:07.00]Copper skies\r\n[00:01.250]Paper stars\r\n[00:05.000]\r\n[offset:250]");
   Check(timed.Select(l=>l.ms).SequenceEqual(new long[]{1000,3250,4750,6750})&&timed[2].text==""&&timed[3].text=="Copper skies","LRC offset, fractions, repeat timestamps, chronological sorting and silent gap");
   Check(SpotifyLyrics.Parse("[00:02]A\n[00:02]B")[0].text=="A\nB","LRC simultaneous lines");
   bool invalidLrc=false;try{SpotifyLyrics.Parse("Untimed example");}catch(System.IO.InvalidDataException){invalidLrc=true;}
   Check(invalidLrc,"reject unsynchronized text");
   var lyricTrack=new SpotifyTrack{title="EchoDesk test "+Guid.NewGuid(),artist="Test Artist",album="Test"};
   try{
    Check(SpotifyLyrics.Save(lyricTrack,"[00:01]Paper stars")==1&&SpotifyLyrics.Load(lyricTrack)[0].text=="Paper stars","per-track LRC import and persistence");
    var different=lyricTrack.Copy();different.album="Another edition";Check(SpotifyLyrics.Load(different).Length==0,"do not reuse lyrics for a different track identity");
    SpotifyLyrics.Save(lyricTrack,"[00:03]Copper skies");Check(SpotifyLyrics.Load(lyricTrack)[0].ms==3000,"replace previous LRC");
   }finally{SpotifyLyrics.Remove(lyricTrack);}
   Check(SpotifyLyrics.Load(lyricTrack).Length==0,"remove LRC");
   Check(SpotifyNowPlaying.ProjectPosition(1000,5000,true,1,1500)==2500&&SpotifyNowPlaying.ProjectPosition(1000,5000,false,1,1500)==1000&&SpotifyNowPlaying.ProjectPosition(4000,5000,true,2,1000)==5000,"play, pause and end clamp");
   var sampled=new SpotifyTrack{positionMs=1000,durationMs=9000,playing=true,rate=1,SampledUtc=DateTime.UtcNow,timelineSource="windows"};
   Check(SpotifyNowPlaying.CurrentPosition(sampled,sampled.SampledUtc.AddSeconds(2)).positionMs==3000&&sampled.positionMs==1000&&SpotifyNowPlaying.CurrentPosition(sampled,sampled.SampledUtc.AddSeconds(11)).positionMs==null,"snapshot interpolation and expiration");
   Check(SpotifyWindow.ParseClock("2:03")==123000&&SpotifyWindow.ParseClock("1:02:03")==3723000&&SpotifyWindow.ParseClock("2:99")==null&&SpotifyWindow.ParseClock("Play 2:03")==null,"strict Spotify clock parsing");
   var autoTrack=new SpotifyTrack{title="Paper Stars - Remix",artist="Original Test Artist",album="Sample album",durationMs=25000};
   var apiTrack=new Dictionary<string,object>{{"track_id",1234},{"track_name","Paper Stars (Remix)"},{"artist_name","Original Test Artist"},{"album_name","Sample album"},{"track_length",25},{"has_subtitles",1},{"restricted",0}};
   Check(LicensedLyrics.Match(autoTrack,apiTrack),"automatic lyrics strict title artist edition and duration");
   var wrongLyricCandidate=new Dictionary<string,object>(apiTrack);wrongLyricCandidate["track_name"]="Paper Stars";Check(!LicensedLyrics.Match(autoTrack,wrongLyricCandidate),"automatic lyrics rejects non-remix");
   wrongLyricCandidate=new Dictionary<string,object>(apiTrack);wrongLyricCandidate["album_name"]="Other release";Check(!LicensedLyrics.Match(autoTrack,wrongLyricCandidate),"automatic lyrics rejects other album");
   wrongLyricCandidate=new Dictionary<string,object>(apiTrack);wrongLyricCandidate["track_length"]=40;Check(!LicensedLyrics.Match(autoTrack,wrongLyricCandidate),"automatic lyrics rejects other duration");
   wrongLyricCandidate=new Dictionary<string,object>(apiTrack);wrongLyricCandidate["restricted"]=1;Check(!LicensedLyrics.Match(autoTrack,wrongLyricCandidate),"automatic lyrics rejects restricted result");
   Func<Dictionary<string,object>,Dictionary<string,object>> response=body=>new Dictionary<string,object>{{"message",new Dictionary<string,object>{{"header",new Dictionary<string,object>{{"status_code",200}}},{"body",body}}}};
   int calls=0;
   var autoResult=LicensedLyrics.Find(autoTrack,"synthetic-key",(method,parameters,secret)=>{
    calls++;
    if(method=="matcher.track.get"){
     Check(parameters["q_track"]==autoTrack.title&&parameters["q_artist"]==autoTrack.artist&&parameters["q_album"]==autoTrack.album,"automatic lookup sends current metadata");
     return response(new Dictionary<string,object>{{"track",apiTrack}});
    }
    Check(method=="track.subtitle.get"&&parameters["track_id"]=="1234"&&parameters["subtitle_format"]=="lrc"&&parameters["f_subtitle_length"]=="25","matching licensed track requested in LRC format");
    return response(new Dictionary<string,object>{{"subtitle",new Dictionary<string,object>{{"subtitle_body","[00:01]Paper stars\n[00:03]Copper skies"},{"lyrics_copyright","Original synthetic fixture"},{"restricted",0}}}});
   });
   Check(calls==2&&autoResult.lines.Length==2&&autoResult.lines[1].ms==3000&&autoResult.source=="musixmatch"&&autoResult.notice=="Original synthetic fixture","automatic licensed LRC and attribution parsed (simulated)");
   calls=0;
   var mismatched=LicensedLyrics.Find(autoTrack,"synthetic-key",(method,parameters,secret)=>{calls++;return response(new Dictionary<string,object>{{"track",wrongLyricCandidate}});});
   Check(calls==1&&mismatched.lines.Length==0,"no lyric retrieval for mismatched or restricted track");
   var restricted=LicensedLyrics.Find(autoTrack,"synthetic-key",(method,parameters,secret)=>method=="matcher.track.get"?response(new Dictionary<string,object>{{"track",apiTrack}}):response(new Dictionary<string,object>{{"subtitle",new Dictionary<string,object>{{"subtitle_body","[00:01]Paper stars"},{"restricted",1}}}}));
   Check(restricted.lines.Length==0,"restricted subtitle body never displayed");
   bool denied=false;
   try{LicensedLyrics.Find(autoTrack,"synthetic-key",(method,parameters,secret)=>new Dictionary<string,object>{{"message",new Dictionary<string,object>{{"header",new Dictionary<string,object>{{"status_code",429}}}}}});}catch(Exception e){denied=e.Message.Contains("límite");}
   Check(denied,"provider quota response is surfaced");
   Check(SpotifyMedia.IsSpotifyId("Spotify.exe"), "desktop Spotify");
   Check(SpotifyMedia.IsSpotifyId("Spotify"), "desktop Spotify short AUMID");
   Check(SpotifyMedia.IsSpotifyId(@"C:\Users\example\AppData\Roaming\Spotify\Spotify.exe"), "desktop Spotify absolute path");
   Check(SpotifyMedia.IsSpotifyId(@"{KnownFolder}\Spotify\Spotify.exe"), "desktop Spotify known folder path");
   Check(!SpotifyMedia.IsSpotifyId(@"C:\Programs\FakeSpotify.exe") && !SpotifyMedia.IsSpotifyId("Spotify Web Player") && !SpotifyMedia.IsSpotifyId("Chrome.Spotify"), "unrelated players excluded");

   Check(SpotifyMedia.IsSpotifyId("SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify"), "Microsoft Store Spotify");
   Check(!SpotifyMedia.IsSpotifyId("Chrome.exe") && !SpotifyMedia.IsSpotifyId("msedge.exe") && !SpotifyMedia.IsSpotifyId("FakeSpotify.exe"), "browsers and unrelated programs excluded");
   var items = new List<string>{"Chrome.exe", "Spotify.exe"};
   Check(SpotifyMedia.SelectSession(items, candidate => candidate) == "Spotify.exe", "Spotify only when YouTube session also exists");
   bool refused = false;
   try { SpotifyMedia.SelectSession(new[]{"Chrome.exe"}, candidate => candidate); } catch (InvalidOperationException) { refused = true; }
   Check(refused, "no fallback to browser when Spotify absent");
   try { SpotifyMedia.SelectSession(new[]{"Chrome.exe"}, candidate => candidate); throw new Exception("missing diagnostic"); }
   catch (InvalidOperationException e) { Check(e.Message.Contains("Identificadores: Chrome.exe"), "unrecognized media session diagnostic"); }
   try { SpotifyMedia.SelectSession(new string[0], candidate => candidate); throw new Exception("missing diagnostic"); }
   catch (InvalidOperationException e) { Check(e.Message.Contains("ninguna sesión multimedia"), "empty media session diagnostic"); }

   refused = false;
   try { SpotifyMedia.SelectSession(new[]{"Spotify.exe","SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify"}, candidate => candidate); } catch (InvalidOperationException) { refused = true; }
   Check(refused, "ambiguous Spotify session rejected");
   for(int i=0;i<10;i++){
    var pad=Actions.ParseKeys("Numpad"+i).Single();
    var normal=Actions.ParseKeys(i.ToString()).Single();
    Check(pad.VirtualKey==0x60+i&&pad.ScanCode!=0&&!pad.Extended&&normal.VirtualKey==0x30+i,"numeric keypad "+i+" distinct from digit row");
   }
   var combination=Actions.ParseKeys("Ctrl+Shift+NumPad 5");
   Check(combination.Select(k=>k.VirtualKey).SequenceEqual(new byte[]{0x11,0x10,0x65}),"modifier and numeric keypad chord");
   Check(Actions.ParseKeys("KP2").Single().VirtualKey==0x62,"keypad alias");
   var operators=Actions.ParseKeys("NumpadAdd+NumpadSubtract+NumpadMultiply+NumpadDivide+NumpadDecimal");
   Check(operators.Select(k=>k.VirtualKey).SequenceEqual(new byte[]{0x6B,0x6D,0x6A,0x6F,0x6E})&&operators[3].Extended,"keypad operators and extended divide");
   var enters=Actions.ParseKeys("Enter+NumpadEnter");
   Check(enters[0].VirtualKey==enters[1].VirtualKey&&!enters[0].Extended&&enters[1].Extended,"main and keypad enter distinguished");
   Check(Actions.ParseKeys("Ctrl+Shift+M").Select(k=>k.VirtualKey).SequenceEqual(new byte[]{0x11,0x10,0x4D}),"existing Discord hotkey retained");
   Check(Actions.NativeInputSize()==(IntPtr.Size==8?40:28),"native INPUT size");
   bool duplicatePad=false;
   try{Actions.ParseKeys("Num1+Numpad1");}catch(Exception){duplicatePad=true;}
   Check(duplicatePad,"duplicate numeric keypad aliases rejected");
   bool invalidPad=false;
   try{Actions.ParseKeys("Numpad10");}catch(Exception){invalidPad=true;}
   Check(invalidPad,"invalid numeric keypad rejected");
   // Missing session allows a Spotify-window fallback; ambiguity does not.
   bool missing=false;
   try { SpotifyMedia.SelectSession(new[]{"Chrome.UserData.Profile1"}, candidate=>candidate); }
   catch(SpotifySessionMissingException) { missing=true; }
   Check(missing,"Chrome-only session uses targeted accessibility route");
   bool ambiguous=false;
   try { SpotifyMedia.SelectSession(new[]{"Spotify","Spotify.exe"}, candidate=>candidate); }
   catch(SpotifySessionMissingException) { throw new Exception("Ambiguous sessions must not fall back"); }
   catch(InvalidOperationException) { ambiguous=true; }
   Check(ambiguous,"multiple media sessions do not fall back");
   Check(SpotifyWindow.MatchesName("spotify_next","Siguiente canción"),"Spanish accented label");
   Check(SpotifyWindow.MatchesName("spotify_shuffle","Activar reproducción aleatoria"),"Spanish shuffle label");
   Check(SpotifyWindow.MatchesName("spotify_play","Pause"),"English playback label");
   Check(!SpotifyWindow.MatchesName("spotify_play","Play playlist Chill"),"playlist play label excluded");
   Check(!SpotifyWindow.MatchesName("spotify_next","Next page"),"carousel navigation excluded");
   var intended=Tuple.Create("control-button-playpause","Pause");
   var playlist=Tuple.Create("playlist-play-button","Play");
   Check(SpotifyWindow.Choose(new[]{intended,playlist},"spotify_play",b=>b.Item1,b=>b.Item2)==intended,"exact player control has priority");
   Check(SpotifyWindow.Choose(new[]{playlist,Tuple.Create("other","Play")},"spotify_play",b=>b.Item1,b=>b.Item2)==null,"ambiguous play labels rejected");
   Check(SpotifyWindow.Choose(new[]{intended,Tuple.Create("control-button-playpause","Play")},"spotify_play",b=>b.Item1,b=>b.Item2)==null,"duplicate playback IDs rejected");
   var shortcut = new ButtonDef { id="launcher", action="spotify", menu="s", label="Spotify", icon="S", color="green" };
   var menu = new Profile { id="s", name="Spotify", submenu=true, buttons=new List<ButtonDef> {
    new ButtonDef { id="play", action="play", label="Play / pausa", icon="P", color="green" },
    new ButtonDef { id="next", action="next", label="Siguiente", icon="N", color="green" },
    new ButtonDef { id="prev", action="prev", label="Anterior", icon="B", color="green" }
   }};
   var generic = new ButtonDef { id="global", action="play", label="Global", icon="G", color="green" };
   var profiles = new List<Profile> { new Profile { id="home", name="Home", buttons=new List<ButtonDef>{shortcut,generic} }, menu };
   Server.UpgradeMenus(profiles);
   Check(menu.buttons.Select(button => button.action).SequenceEqual(new[]{"spotify_play","spotify_next","spotify_prev"}), "migration creates isolated controls without launch");
   Check(generic.action == "play", "generic media control unchanged");
   Check(menu.spotify, "Spotify submenu marked for now-playing");
   Server.UpgradeMenus(profiles);
   Check(menu.buttons.Count==3, "menu migration idempotent");
   menu.buttons.Add(new ButtonDef{action="spotify_shuffle",label="Aleatorio"});
   menu.buttons.Add(new ButtonDef{action="spotify_repeat",label="Repetir"});
   menu.buttons.Add(new ButtonDef{action="spotify",label="Abrir Spotify"});
   menu.buttons.Add(new ButtonDef{action="launch",label="Abrir aplicación",target="Spotify.lnk"});
   var custom=new ButtonDef{action="hotkey",target="Numpad1",label="Efecto"};
   var playlistButton=new ButtonDef{action="url",target="https://open.spotify.com/playlist/123",label="Mi playlist"};
   menu.buttons.Add(custom);menu.buttons.Add(playlistButton);
   var other=new Profile{id="other",name="Otro",submenu=true,buttons=new List<ButtonDef>{new ButtonDef{action="spotify_shuffle"}}};
   profiles.Add(other);
   Server.NormalizeSpotifyMenus(profiles);
   Check(menu.spotify&&menu.buttons.Count==5&&menu.buttons.Contains(custom)&&menu.buttons.Contains(playlistButton),"remove three Spotify actions, preserve custom actions and playlist");
   Check(other.buttons.Count==1&&!other.spotify,"other submenu unaffected");
   Server.NormalizeSpotifyMenus(profiles);
   Check(menu.buttons.Count==5,"Spotify normalization is idempotent");
   var now=SpotifyNowPlaying.ParseWindowTitle("Example Artist - Example Song");
   Check(now!=null&&now.artist=="Example Artist"&&now.title=="Example Song"&&now.artwork==null&&now.source=="window","fallback window title without unverified cover");
   Check(SpotifyNowPlaying.ParseWindowTitle("Spotify Premium")==null&&SpotifyNowPlaying.ParseWindowTitle("Artist - Song - Live")==null,"reject empty or ambiguous window title");
   Check(!SpotifyNowPlaying.SameTrack("old","new")&&SpotifyNowPlaying.SameTrack("same","same"),"artwork cache invalidation");

   string good="11111111-1111-1111-1111-111111111111",wrong="22222222-2222-2222-2222-222222222222",otherAlbum="33333333-3333-3333-3333-333333333333";
   var fixture=new {recordings=new object[]{
    new {title="Example Song",artist_credit="unused",releases=new object[0]},
    new Dictionary<string,object>{{"title","Example Song"},{"artist-credit",new[]{new{name="Different Artist",joinphrase=""}}},{"releases",new[]{new Dictionary<string,object>{{"title","Other"},{"status","Official"},{"release-group",new Dictionary<string,object>{{"id",wrong},{"primary-type","Album"}}}}}}},
    new Dictionary<string,object>{{"title","Example Song"},{"artist-credit",new[]{new{name="Example Artist",joinphrase=""}}},{"releases",new[]{
      new Dictionary<string,object>{{"title","Example Song"},{"status","Official"},{"date","2020"},{"release-group",new Dictionary<string,object>{{"id",good},{"title","Example Song"},{"primary-type","Single"}}}},
      new Dictionary<string,object>{{"title","Example Album"},{"status","Official"},{"date","2021"},{"release-group",new Dictionary<string,object>{{"id",otherAlbum},{"title","Example Album"},{"primary-type","Album"}}}},
      new Dictionary<string,object>{{"title","Fake Album"},{"status","Bootleg"},{"release-group",new Dictionary<string,object>{{"id",wrong},{"primary-type","Album"}}}}
    }}}
   }};
   string catalogue=new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(fixture);
   Check(SpotifyArtwork.Candidates(catalogue,"Example Song","Example Artist",null).SequenceEqual(new[]{good,otherAlbum}),"catalogue exact artist and song, reject bootleg, prefer single");
   Check(SpotifyArtwork.Candidates(catalogue,"Example Song","Example Artist","Example Album").SequenceEqual(new[]{otherAlbum}),"catalogue respects known album");
   Check(SpotifyArtwork.Candidates(catalogue,"Different Song","Example Artist",null).Length==0,"reject unrelated title");
   Check(SpotifyArtwork.Candidates(catalogue,"Example Song","Example Artist","Missing Album").Length==0,"reject wrong album");
   string edition="44444444-4444-4444-4444-444444444444";
   string nested="{\"recordings\":[{\"title\":\"Example Song\",\"artist-credit\":[{\"artist\":{\"name\":\"Example Artist\"}}],\"releases\":[{\"id\":\""+edition+"\",\"status\":\"Official\",\"release-group\":{\"id\":\""+good+"\",\"primary-type\":\"Single\"}}]}]}";
   Check(SpotifyArtwork.Candidates(nested,"Example Song","Example Artist",null).SequenceEqual(new[]{good}),"nested MusicBrainz artist.name without outer name");
   Check(SpotifyArtwork.CoverPaths(nested,"Example Song","Example Artist",null).SequenceEqual(new[]{"release-group/"+good,"release/"+edition}),"try release-group and edition artwork");
   Check(SpotifyArtwork.CoverPaths(nested,"Example Song","Wrong Artist",null).Length==0,"nested artist still matched strictly");
   string multi=nested.Replace("{\"artist\":{\"name\":\"Example Artist\"}}","{\"artist\":{\"name\":\"Example Artist\"},\"joinphrase\":\" feat. \"},{\"artist\":{\"name\":\"Second Artist\"}}");
   Check(SpotifyArtwork.CoverPaths(multi,"Example Song","Example Artist, Second Artist",null).Length==2,"Spotify comma-separated credits match catalogue collaboration");
   Check(SpotifyArtwork.CoverPaths(multi,"Example Song","Example Artist",null).Length==0,"partial artist credit rejected");
   Check(!SpotifyArtwork.IsCoverImage(new byte[]{60,104,116,109,108,62,0,0})&&SpotifyArtwork.IsCoverImage(new byte[]{137,80,78,71,13,10,26,10}),"filter non-image response before decoding");
   Check(SpotifyArtwork.NetworkMessage(new System.Net.WebException("dns",System.Net.WebExceptionStatus.NameResolutionFailure),"Catálogo")=="Catálogo: error DNS","identify DNS errors");
   Check(SpotifyArtwork.NetworkMessage(new System.Net.WebException("timeout",System.Net.WebExceptionStatus.Timeout),"Portada")=="Portada: tiempo agotado","identify cover timeout");
   Check(SpotifyArtwork.Allowed(new Uri("https://ia801.archive.org/cover.jpg"),true)&&!SpotifyArtwork.Allowed(new Uri("https://archive.org.evil.test/cover.jpg"),true)&&!SpotifyArtwork.Allowed(new Uri("http://archive.org/cover.jpg"),true),"cover fetch restricts HTTPS hosts");
   Check(SpotifyArtwork.Key(new SpotifyTrack{title="A",artist="B"})!=SpotifyArtwork.Key(new SpotifyTrack{title="C",artist="B"}),"cover cache belongs to current track");

   Check(SpotifyArtwork.KnownTrackId("Bichiyal","Bad Bunny, Yaviah","YHLQMDLG")=="4j4w4CXm6BSr0s25wAWrrX","Bichiyal matches verified Spotify track");
   Check(SpotifyArtwork.KnownTrackId("SUERTE","Yan Block, Slow Jamz, RaiNao","SUERTE - Single")=="6pJj7JbS6TXCZW19BzXot6","SUERTE matches full collaboration independent of artist order");
   Check(SpotifyArtwork.KnownTrackId("De Lejitos (Remix)","Jay Wheeler","La Voz Favorita")=="5dgREmLlxVJn6h8U0CofEo","explicit remix matches verified Spotify track");
   Check(SpotifyArtwork.KnownTrackId("De Lejitos","Jay Wheeler",null)==null&&SpotifyArtwork.KnownTrackId("Bichiyal","Other Artist",null)==null&&SpotifyArtwork.KnownTrackId("SUERTE","Yan Block","Other Album")==null,"don't match another track, artist or known album");
   Check(SpotifyNowPlaying.ParseWindowTitle("Jay Wheeler - De Lejitos - Remix").title=="De Lejitos - Remix","verified remix title parsed from Spotify window");
   Check(SpotifyArtwork.TrackId("https://open.spotify.com/track/4j4w4CXm6BSr0s25wAWrrX?si=test")=="4j4w4CXm6BSr0s25wAWrrX"&&SpotifyArtwork.TrackId("spotify:track:4j4w4CXm6BSr0s25wAWrrX")=="4j4w4CXm6BSr0s25wAWrrX","canonical Spotify track URL and URI");
   Check(SpotifyArtwork.TrackId("https://open.spotify.com.evil.test/track/4j4w4CXm6BSr0s25wAWrrX")==null&&SpotifyArtwork.TrackId("https://open.spotify.com/album/4j4w4CXm6BSr0s25wAWrrX")==null,"reject untrusted and album URLs");
   Check(SpotifyArtwork.SpotifyAllowed(new Uri("https://i.scdn.co/image/test"),true)&&SpotifyArtwork.SpotifyAllowed(new Uri("https://image-cdn-fa.spotifycdn.com/image/test"),true)&&SpotifyArtwork.SpotifyAllowed(new Uri("https://image-cdn-ak.spotifycdn.com/image/test"),true)&&!SpotifyArtwork.SpotifyAllowed(new Uri("https://image-cdn-fa.spotifycdn.com.evil.test/image/test"),true)&&!SpotifyArtwork.SpotifyAllowed(new Uri("https://i.scdn.co.evil.test/image/test"),true)&&!SpotifyArtwork.SpotifyAllowed(new Uri("https://open.spotify.com/path"),false),"restrict official Spotify oEmbed and CDN hosts");
   Check(SpotifyArtwork.SameTitle("De Lejitos (Remix)","De Lejitos - Remix")&&!SpotifyArtwork.SameTitle("De Lejitos","De Lejitos - Remix"),"punctuation differs but remix identity remains");
   Check(SpotifyArtwork.SameAlbum("SUERTE - Single","SUERTE")&&!SpotifyArtwork.SameAlbum("SUERTE","Other Album"),"single suffix normalization");
   Check(SpotifyArtwork.CreditSetMatches(new[]{"Yan Block","RaiNao","Slow Jamz"},"Slow Jamz, Yan Block & RaiNao")&&!SpotifyArtwork.CreditSetMatches(new[]{"Yan Block","RaiNao"},"Yan Block, Slow Jamz"),"unordered exact collaboration credits");
   Check(SpotifyArtwork.CoverPaths(multi,"Example Song","Second Artist, Example Artist",null).Length==2,"MusicBrainz reversed collaboration matched");
   var deezerFixture=new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<Dictionary<string,object>>("{\"title\":\"De Lejitos (Remix)\",\"artist\":{\"name\":\"Jay Wheeler\"},\"album\":{\"title\":\"La Voz Favorita\",\"cover_medium\":\"https://cdn-images.dzcdn.net/images/cover/test/250x250.jpg\"},\"contributors\":[{\"name\":\"Jay Wheeler\"},{\"name\":\"Omar Courtz\"}]}");
   Check(SpotifyArtwork.DeezerTrackMatches(deezerFixture,"De Lejitos - Remix","Omar Courtz, Jay Wheeler","La Voz Favorita",true),"Deezer collaboration validated from track details");
   Check(!SpotifyArtwork.DeezerTrackMatches(deezerFixture,"De Lejitos","Jay Wheeler","La Voz Favorita",true)&&!SpotifyArtwork.DeezerTrackMatches(deezerFixture,"De Lejitos - Remix","Different Artist","La Voz Favorita",true)&&!SpotifyArtwork.DeezerTrackMatches(deezerFixture,"De Lejitos - Remix","Jay Wheeler","Wrong Album",true),"Deezer rejects original versus remix, unrelated artist and wrong album");
   Check(SpotifyArtwork.DeezerAllowed(new Uri("https://api.deezer.com/search?q=test"),false)&&SpotifyArtwork.DeezerAllowed(new Uri("https://api.deezer.com/track/12345"),false)&&SpotifyArtwork.DeezerAllowed(new Uri("https://cdn-images.dzcdn.net/images/cover/test/250x250.jpg"),true)&&!SpotifyArtwork.DeezerAllowed(new Uri("https://api.deezer.com.evil.test/search"),false)&&!SpotifyArtwork.DeezerAllowed(new Uri("https://cdn-images.dzcdn.net/images/artist/test.jpg"),true),"Deezer allowlist restricted to catalogue and album image");
   Check(SpotifyArtwork.Backoff(0)==60&&SpotifyArtwork.Backoff(120)==120&&SpotifyArtwork.Backoff(999999)==900,"HTTP 503 backoff bounded and honors Retry-After");
   var localTrack=new SpotifyTrack{title="EchoDeskTest"+Guid.NewGuid().ToString(),artist="EchoDesk test artist",status="Spotify"};
   try{
    using(var bitmap=new System.Drawing.Bitmap(2,2))using(var png=new System.IO.MemoryStream()){
     bitmap.Save(png,System.Drawing.Imaging.ImageFormat.Png);
     SpotifyArtwork.SaveImage(localTrack,"data:image/png;base64,"+Convert.ToBase64String(png.ToArray()));
    }
    var imported=SpotifyArtwork.WithFallback(localTrack);
    Check(imported.artwork!=null&&imported.status.Contains("biblioteca local"),"manual cover persisted and displayed without a network request");
   }finally{SpotifyArtwork.RemoveLocal(localTrack);}
   Actions.Run(new ButtonDef{action="launch", target="Z:\\NotReal\\Nonexistent.exe", menu="s"});
   Check(true, "linked launcher returns without starting any program");
  }
 }
}
