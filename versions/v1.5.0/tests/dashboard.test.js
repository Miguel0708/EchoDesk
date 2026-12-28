'use strict';
const fs = require('fs'), assert = require('assert'), vm = require('vm'), path = require('path');
const html = fs.readFileSync(path.join(__dirname, '../src/dashboard.html'), 'utf8');
const code = html.match(/<script>([\s\S]*?)<\/script>/)[1];
// Use the real functions with a simulated panel, no PC actions.
const runCode = code.slice(code.indexOf('function run('),code.indexOf('function spotifyProfile('));
const menuCode = code.slice(code.indexOf('function btn('),code.indexOf('function importApp('));
let requests=0, entered=null, message='', counter=0;
const context = vm.createContext({busy:false,profiles:[],enterMenu(m){entered=m;return true;},toast(m){message=m;},id(){return 'id'+(++counter);},api(){requests++;throw new Error('unexpected API request');}});
vm.runInContext(runCode+'\n'+menuCode,context);
context.run({action:'spotify',menu:'spotify-menu'},{});
assert.strictEqual(entered,'spotify-menu');
assert.strictEqual(requests,0);
const menu = context.makeMenu({name:'Spotify',template:'spotify',action:'launch',target:'Spotify.lnk'});
assert.deepStrictEqual(Array.from(menu.buttons,b=>b.action),['spotify_prev','spotify_play','spotify_next','volup','voldown']);
assert.strictEqual(menu.spotify,true);
const discord=context.makeMenu({name:'Discord',template:'discord',action:'launch',target:'Discord.lnk'});
assert.strictEqual(discord.buttons[discord.buttons.length-1].action,'launch');
assert.strictEqual(discord.spotify,false);
console.log('PASS: linked Spotify icon navigates only; Spotify template contains only five controls; other launchers retained');

// Test the actual capture mapping without a browser or physical keyboard.
const keyCode=code.slice(code.indexOf('function hotkeyFromEvent('),code.indexOf('function stopHotkeyCapture('));
vm.runInContext(keyCode,context);
function event(code,key,extra){return Object.assign({code,key,location:0},extra||{});}
for(let i=0;i<10;i++){
 assert.strictEqual(context.hotkeyFromEvent(event('Numpad'+i,String(i),{location:3})),'Numpad'+i);
 assert.strictEqual(context.hotkeyFromEvent(event('Digit'+i,String(i))),String(i));
}
assert.strictEqual(context.hotkeyFromEvent(event('Numpad1','End',{location:3})),'Numpad1');
assert.strictEqual(context.hotkeyFromEvent(event('Numpad5','5',{location:3,ctrlKey:true,shiftKey:true})),'Ctrl+Shift+Numpad5');
assert.strictEqual(context.hotkeyFromEvent(event('NumpadEnter','Enter',{location:3})),'NumpadEnter');
assert.strictEqual(context.hotkeyFromEvent(event('Enter','Enter')),'Enter');
assert.strictEqual(context.hotkeyFromEvent(event('NumpadAdd','+',{location:3})),'NumpadAdd');
assert.strictEqual(context.hotkeyFromEvent(event('NumpadDivide','/',{location:3})),'NumpadDivide');
assert.strictEqual(context.hotkeyFromEvent(event('','End',{location:3})),'Numpad1');
assert.strictEqual(context.hotkeyFromEvent(event('ControlLeft','Control',{ctrlKey:true})),'');
assert.strictEqual(context.hotkeyFromEvent(event('KeyM','m',{ctrlKey:true,shiftKey:true})),'Ctrl+Shift+M');
console.log('PASS: capture distinguishes keypad, ordinary keys, operators and chords');

const trackCode=code.slice(code.indexOf('function spotifyProfile('),code.indexOf('function drawSpotify('));
vm.runInContext(trackCode,context);
assert.strictEqual(context.spotifyProfile(menu),true);
assert.strictEqual(context.spotifyProfile(discord),false);
const track=context.trackText({title:'My song',artist:'My artist',status:'Reproduciendo',artwork:'data:image/png;base64,AAAA'});
assert.strictEqual(track.title,'My song');assert.strictEqual(track.artist,'My artist');assert.strictEqual(track.art,'data:image/png;base64,AAAA');
assert.strictEqual(context.trackText({title:'Other',artwork:'https://example.com/wrong.png'}).art,null);
assert.strictEqual(context.trackText({title:'',artwork:'data:image/png;base64,AAAA'}).art,null);
assert.strictEqual(context.trackText({title:'New track',artist:'',artwork:null}).artist,'Artista no disponible');
console.log('PASS: now playing only on Spotify profile, real metadata and safe missing artwork state');

// The backdrop is cleared immediately on a changed/missing track or image error.
const nodes={};
function node(name){return nodes[name]||(nodes[name]={hidden:false,textContent:'',attrs:{},style:{vars:{},setProperty(k,v){this.vars[k]=v;},removeProperty(k){delete this.vars[k];}},getAttribute(k){return this.attrs[k]||null;},removeAttribute(k){delete this.attrs[k];},set src(v){this.attrs.src=v;},get src(){return this.attrs.src;}});}
context.$=node;context.spotifyView='spotify';context.session={admin:false};
vm.runInContext(code.slice(code.indexOf('function setSpotifyBackdrop('),code.indexOf('function refreshSpotify(')),context);
const art='data:image/png;base64,AAAA',art2='data:image/png;base64,BBBB';
context.drawSpotify({title:'Track A',artist:'Artist',artwork:art});
assert.strictEqual(node('mainPanel').style.vars['--spotify-cover'],undefined);
node('nowArt').onload();
assert.strictEqual(node('mainPanel').style.vars['--spotify-cover'],'url("'+art+'")');
context.drawSpotify({title:'Track B',artist:'Artist',artwork:art2});
assert.strictEqual(node('mainPanel').style.vars['--spotify-cover'],undefined);
node('nowArt').onload();
assert.strictEqual(node('mainPanel').style.vars['--spotify-cover'],'url("'+art2+'")');
node('nowArt').onerror();
assert.strictEqual(node('mainPanel').style.vars['--spotify-cover'],undefined);
context.drawSpotify({title:'Track C',artist:'Artist',status:'Catálogo: error DNS',artwork:null});
assert.strictEqual(node('nowStatus').textContent,'Catálogo: error DNS');
assert.strictEqual(node('nowArt').getAttribute('src'),null);
assert.ok(html.includes('.main.spotify-theme:before')&&html.includes('filter:blur(26px)'));
assert.ok(!html.includes('#153b2a'));
console.log('PASS: dynamic blur follows loaded cover; old cover cleared on change/error; neutral fallback');

const lyrics=[{ms:1000,text:'Paper stars'},{ms:3000,text:'Copper skies'},{ms:5000,text:''}];
assert.strictEqual(context.lyricIndexAt(lyrics,999),-1);
assert.strictEqual(context.lyricIndexAt(lyrics,1000),0);
assert.strictEqual(context.lyricIndexAt(lyrics,4999),1);
assert.strictEqual(context.lyricIndexAt(lyrics,5000),2);
assert.strictEqual(context.lyricIndexAt(lyrics,1100),0);
assert.strictEqual(context.parseLyricTime('1:23.5'),83500);
assert.strictEqual(context.parseLyricTime('12,5'),12500);
assert.strictEqual(context.parseLyricTime('1:60'),null);
assert.strictEqual(context.lyricClockPosition({pos:1000,duration:5000,playing:true,rate:1,at:100},2100),3000);
assert.strictEqual(context.lyricClockPosition({pos:1000,duration:5000,playing:false,rate:1,at:100},2100),1000);
assert.strictEqual(context.lyricClockPosition({pos:4000,duration:5000,playing:true,rate:1,at:100},2100),5000);
assert.strictEqual(context.lyricClockPosition({pos:1000,duration:5000,playing:true,rate:1,at:100},11000),null);
assert.notStrictEqual(context.lyricKey({title:'Example',artist:'Artist',album:'A'}),context.lyricKey({title:'Example',artist:'Artist',album:'B'}));
console.log('PASS: timed lyric selection, pause/seek/end, stale clocks, manual time and track identity');

assert.strictEqual(context.letrasSearchUrl({title:'Paper stars & light',artist:'Test artist'}),'https://www.google.com/search?q=site%3Aletras.com%20Paper%20stars%20%26%20light%20Test%20artist');
assert.strictEqual(context.letrasSearchUrl(null),'');
assert.ok(html.includes('type="password" maxlength="256"')&&html.includes('rel="noopener noreferrer"'));
console.log('PASS: Letras.com search safely encodes current song and provider key uses a password field');

// Exercise the real adaptive quality decision and verify screen UI is integrated.
const displayCode=code.slice(code.indexOf('function displayNextLevel('),code.indexOf('function displayNotice('));
vm.runInContext(displayCode,context);
assert.strictEqual(context.displayNextLevel(2,95,0),1);
assert.strictEqual(context.displayNextLevel(0,100,0),0);
assert.strictEqual(context.displayNextLevel(1,30,24),1);
assert.strictEqual(context.displayNextLevel(1,30,25),2);
assert.strictEqual(context.displayNextLevel(2,20,200),2);
assert.strictEqual(context.displayNextLevel(2,45,0),2);
assert.ok(html.includes('id="displayCanvas"')&&html.includes('monitorButton.onclick=openDisplay'));
assert.ok(code.includes("xhr.open('POST','/api/display/frame',true)")&&code.includes("xhr.responseType='blob'"));
assert.ok(code.includes('if(g!==displayGeneration||!displayToken||!displayOpen||document.hidden||displayXhr)return;'));
assert.ok(code.indexOf('requestAnimationFrame(function(){',code.indexOf('function displayFrame('))<code.indexOf('displaySchedule(g,Math.max(0,1000/Number('));
assert.ok(code.includes('URL.revokeObjectURL')&&code.includes("document.addEventListener('visibilitychange'"));
console.log('PASS: adaptive image profiles, single pending frame, binary JPEG and viewer cleanup');

// Streaming parser handles arbitrary HTTP chunk boundaries, multiple frames, and bounded lengths.
context.Uint8Array=Uint8Array;context.DataView=DataView;
vm.runInContext(code.slice(code.indexOf('function displayFrameParser('),code.indexOf('function displayNextLevel(')),context);
const rendered=[];const parse=context.displayFrameParser(frame=>rendered.push(Array.from(frame)));
const framed=Uint8Array.from([4,0,0,0,255,216,255,217,5,0,0,0,255,216,1,255,217]);
parse(framed.subarray(0,2));parse(framed.subarray(2,7));parse(framed.subarray(7,14));parse(framed.subarray(14));
assert.deepStrictEqual(rendered,[[255,216,255,217],[255,216,1,255,217]]);
assert.throws(()=>parse(Uint8Array.from([0,0,32,1])),/inválido/);
const rect={left:10,top:20,width:800,height:500};
assert.strictEqual(context.displayMapPoint(rect,800,400,10,20,false),null);
let pt=context.displayMapPoint(rect,800,400,410,270,false);
assert.strictEqual(pt.x,.5);assert.strictEqual(pt.y,.5);
pt=context.displayMapPoint(rect,800,400,-100,900,true);assert.strictEqual(pt.x,0);assert.strictEqual(pt.y,1);
assert.ok(code.includes("fetch('/api/display/stream'")&&code.includes('streamLatest=frame')&&code.includes("api('display/input',job)"));
assert.ok(html.includes('id="displayFps"')&&html.includes('id="displayModeApply"')&&html.includes('id="displayAllowTouch"'));
console.log('PASS: bounded binary stream parser, letterbox pointer coordinates, touch and monitor controls');

// Battery helpers and QR generation remain pure and require no network service.
vm.runInContext(code.slice(code.indexOf('function realPercent('),code.indexOf('function batterySymbol(')),context);
vm.runInContext(code.slice(code.indexOf('function qrMatrix('),code.indexOf('function paintQr(')),context);
assert.strictEqual(context.realPercent(null),null);
assert.strictEqual(context.realPercent('86'),null);
assert.strictEqual(context.realPercent(255),null);
assert.strictEqual(context.realPercent(0),0);
assert.strictEqual(context.computerTitle({computer:'desktop'}),'PC de escritorio');
assert.strictEqual(context.computerTitle({computer:'laptop'}),'Laptop');
assert.ok(context.powerTitle({internalBattery:false,power:'ac'}).includes('Sin batería interna'));
const qr=context.qrMatrix('http://192.168.1.105:8765/');
assert.strictEqual(qr.length,25);
assert.ok(qr.every(row=>row.length===25&&row.every(x=>x===0||x===1)));
assert.strictEqual(context.qrMatrix('https://example.com/'),null);
assert.strictEqual(qr[17][8],1);
assert.ok(code.includes('renderNetworks(d.networks)')&&code.includes('renderBattery(d.battery)'));
console.log('PASS: Battery Hub unknown values and device type, live IP updates, local QR matrix');
