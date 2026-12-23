'use strict';
const fs = require('fs'), assert = require('assert'), vm = require('vm'), path = require('path');
const html = fs.readFileSync(path.join(__dirname, '../src/dashboard.html'), 'utf8');
const code = html.match(/<script>([\s\S]*?)<\/script>/)[1];
// Use the real functions with a simulated panel, no PC actions.
const runCode = code.slice(code.indexOf('function run('),code.indexOf('function render('));
const menuCode = code.slice(code.indexOf('function btn('),code.indexOf('function importApp('));
let requests=0, entered=null, message='', counter=0;
const context = vm.createContext({busy:false,profiles:[],enterMenu(m){entered=m;return true;},toast(m){message=m;},id(){return 'id'+(++counter);},api(){requests++;throw new Error('unexpected API request');}});
vm.runInContext(runCode+'\n'+menuCode,context);
context.run({action:'spotify',menu:'spotify-menu'},{});
assert.strictEqual(entered,'spotify-menu');
assert.strictEqual(requests,0);
const menu = context.makeMenu({name:'Spotify',template:'spotify',action:'launch',target:'Spotify.lnk'});
assert.deepStrictEqual(Array.from(menu.buttons,b=>b.action),['spotify_prev','spotify_play','spotify_next','spotify_shuffle','spotify_repeat','volup','voldown','launch']);
assert.strictEqual(menu.buttons[7].menu,'');
console.log('PASS: linked Spotify icon navigates only; template has targeted media controls and explicit launch');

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
