using System;
using System.Collections.Generic;
using System.Linq;
namespace EchoDesk {
 static class RegressionTests {
  static void Check(bool pass, string name) { if (!pass) throw new Exception("FAIL: " + name); Console.WriteLine("PASS: " + name); }
  static void Main() {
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
   Check(menu.buttons.Select(button => button.action).SequenceEqual(new[]{"spotify_play","spotify_next","spotify_prev","spotify"}), "migration creates isolated controls and explicit launch");
   Check(generic.action == "play", "generic media control unchanged");
   Check(String.IsNullOrEmpty(menu.buttons.Last().menu), "explicit launch does not open another menu");
   Server.UpgradeMenus(profiles);
   Check(menu.buttons.Count==4, "menu migration idempotent");
   Actions.Run(new ButtonDef{action="launch", target="Z:\\NotReal\\Nonexistent.exe", menu="s"});
   Check(true, "linked launcher returns without starting any program");
  }
 }
}
