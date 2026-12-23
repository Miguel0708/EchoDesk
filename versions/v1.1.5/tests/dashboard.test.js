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
