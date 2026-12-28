namespace RestApiCommunication.LogViewer;

/// <summary>
/// The page's only script, inlined into a &lt;script&gt; block at the end of &lt;body&gt;.
/// </summary>
/// <remarks>
/// It exists for the clipboard and for file downloads, neither of which has an HTML equivalent.
/// Everything else on the page — collapse/expand, the [+]/[-] markers, the theme — is markup and CSS.
/// <para>
/// <b>The <c>execCommand</c> fallback is load-bearing, not legacy politeness.</b>
/// <c>navigator.clipboard</c> only exists in a secure context, and an internal log viewer is often
/// reached over plain http — so on the very host these logs are served from, the modern API is
/// <c>undefined</c> and the fallback is the only path that works. It also covers a clipboard
/// permission the user has denied.
/// </para>
/// <para>
/// One delegated listener on <c>document</c> handles all five actions, so it needs no
/// DOMContentLoaded and does not care how many blocks the page has.
/// </para>
/// </remarks>
internal static class LogHtmlScript
{
    /// <summary>
    /// Runs in &lt;head&gt;, before anything paints, purely to re-apply the stored theme.
    /// </summary>
    /// <remarks>
    /// Separate from <see cref="Js"/> on purpose: that block sits at the end of &lt;body&gt;, and
    /// restoring the theme there would let the page paint in the default palette first and visibly
    /// repaint. <c>localStorage</c> throws on a <c>file://</c> origin in Chrome, so the try/catch is
    /// expected to fire — the theme then simply lasts the session instead of persisting.
    /// </remarks>
    internal const string HeadJs =
        "try{" +
        "var t=localStorage.getItem('restapi-log-theme');if(t)document.documentElement.dataset.theme=t;" +
        // Applied here rather than at the end of <body> for the same reason as the theme: switching a
        // whole page of payloads from wrapped to not is a visible reflow if it happens after paint.
        "if(localStorage.getItem('restapi-log-wrap')==='off')document.documentElement.dataset.wrap='off';" +
        // The font's resolved stack (and web-font href) are stored alongside its value, so this can
        // apply them without waiting for the <select> to exist and be readable.
        "var f=JSON.parse(localStorage.getItem('restapi-log-font')||'null');" +
        "if(f&&f.stack){document.documentElement.style.setProperty('--mono',f.stack);" +
        "if(f.href){var l=document.createElement('link');l.rel='stylesheet';l.href=f.href;" +
        "l.setAttribute('data-font',f.v||'');document.head.appendChild(l);}}" +
        "}catch(e){}";

    internal const string Js = """
(function(){
function legacy(text){
 var ta=document.createElement('textarea');
 ta.value=text;ta.setAttribute('readonly','');
 ta.style.position='fixed';ta.style.top='-1000px';ta.style.opacity='0';
 document.body.appendChild(ta);ta.select();
 var ok=false;
 try{ok=document.execCommand('copy');}catch(e){ok=false;}
 document.body.removeChild(ta);
 return ok;
}
function copy(text){
 if(navigator.clipboard&&window.isSecureContext){
  return navigator.clipboard.writeText(text).then(function(){return true;},function(){return legacy(text);});
 }
 return Promise.resolve(legacy(text));
}
function download(name,text){
 try{
  var blob=new Blob([text],{type:'text/plain;charset=utf-8'});
  var url=URL.createObjectURL(blob);
  var a=document.createElement('a');
  a.href=url;a.download=name;a.style.display='none';
  document.body.appendChild(a);a.click();document.body.removeChild(a);
  setTimeout(function(){URL.revokeObjectURL(url);},2000);
  return true;
 }catch(e){return false;}
}
// The untouched log, carried on .doc as gzip and then base64 — base64 has no HTML-special characters,
// so it needs no escaping and cannot break out of the attribute the way raw text in a <script> block
// could, and the gzip under it takes a 224 KB capture from 306 KB of attribute to 27 KB.
// DecompressionStream is the one new requirement, and it is deliberately affordable here: unlike
// navigator.clipboard it is NOT gated on a secure context, so it works on plain http and on file://.
var RAW=null;
var RAWREADY=(function(){
 var doc=document.querySelector('.doc');
 var b64=doc?doc.getAttribute('data-rawz'):null;
 if(!b64||typeof DecompressionStream!=='function')return Promise.resolve(null);
 try{
  var bin=atob(b64),bytes=new Uint8Array(bin.length);
  for(var i=0;i<bin.length;i++)bytes[i]=bin.charCodeAt(i);
  var gz=new Blob([bytes]).stream().pipeThrough(new DecompressionStream('gzip'));
  return new Response(gz).text().then(function(t){RAW=t;return t;},function(){return null;});
 }catch(e){return Promise.resolve(null);}
})();
// Decoding is async and copying is not: execCommand('copy') — the only clipboard path on plain http,
// see the class remarks — has to run inside the click's own task and so cannot follow an await. That
// is why the decode above is eager and why the hand-off here is synchronous whenever it can be. The
// promise branch is only the race where someone clicks during the few milliseconds a large capture
// takes to inflate, and arriving late beats refusing.
function rawThen(fn){
 if(RAW!==null){fn(RAW);return;}
 RAWREADY.then(fn);
}
// innerText reflects what is RENDERED, so anything folded would read as nothing. Open the scope
// itself when closed (the cURL panel starts that way, hiding its whole subtree) plus every collapsed
// descendant, read, then restore exactly the folds the user had.
function section(btn){
 var scope=btn.closest('details.bk, details.pn');
 var source=scope?scope.querySelector(btn.dataset.target):null;
 if(!source)return null;
 var folded=[];
 if(scope.tagName==='DETAILS'&&!scope.open)folded.push(scope);
 source.querySelectorAll('details:not([open])').forEach(function(d){folded.push(d);});
 folded.forEach(function(d){d.open=true;});
 // Notes the viewer added — the truncation notice — are not part of the payload. innerText reflects
 // rendering, so hiding them is what keeps them out of the clipboard and out of a saved file.
 var notes=source.querySelectorAll('.tr');
 notes.forEach(function(n){n.style.display='none';});
 var text=source.innerText;
 notes.forEach(function(n){n.style.display='';});
 folded.forEach(function(d){d.open=false;});
 return text;
}
// Every header in the section the button labels, one "Name:Value" per line. The section has no
// container element — the label and its header lines are siblings inside the block — so this walks
// forward from the label and stops at whatever begins the next section.
function headers(btn){
 var label=btn.closest('.lb');
 if(!label)return null;
 var out=[];
 for(var el=label.nextElementSibling;el;el=el.nextElementSibling){
  // A "Body:"/"cURL:" section is a <details>, an ordinary one is another .lb line. Either ends this.
  if(el.tagName==='DETAILS'||el.classList.contains('lb'))break;
  var name=el.querySelector('.hn');
  if(name){
   var value=el.querySelector('.hv');
   // No space after the colon: the padding between name and value on screen is column alignment, not
   // part of either, and a pasted "Name: Value" carries the space into the value at the far end.
   out.push(name.textContent+':'+(value?value.textContent:''));
   continue;
  }
  // An indented line is the previous value wrapped, not a header of its own — it rejoins the value
  // it came from rather than becoming a nameless entry. The writer's wrap column is not recoverable,
  // so the parts are joined with a single space.
  if(out.length&&el.classList.contains('hv'))out[out.length-1]+=' '+el.textContent.trim();
 }
 return out.length?out.join('\n'):null;
}
// Feedback for an element whose text IS the payload — flash() swaps the caption, which on a URL would
// replace the thing you just copied. This tints it instead and puts it back.
function mark(el,ok){
 el.classList.add(ok?'ok':'no');
 setTimeout(function(){el.classList.remove('ok','no');},1200);
}
function header(btn){
 // ".l" for a Url:/header line, "summary" for the request block's own URL — same spans either way.
 var line=btn.closest('.l, summary');
 if(!line)return null;
 var name=line.querySelector('.hn');
 if(name){
  var value=line.querySelector('.hv');
  // Same "Name:Value" the whole-section button produces — one header and a set of them have to paste
  // the same way, or the two buttons quietly disagree about what a header line is.
  return name.textContent+':'+(value?value.textContent:'');
 }
 // The Url: line has no name/value split — copy the URL by itself, without the method or the "~".
 var url=line.querySelector('.ur');
 return url?url.textContent:null;
}
// Wrapping is a whole-page mode, not a per-panel one: a capture read half wrapped and half scrolling
// is worse than either. The attribute drives the CSS; this only names the CURRENT state, unlike the
// fold buttons, because "wrap: on" describes what you are looking at.
function setWrap(btn,on){
 if(on)delete document.documentElement.dataset.wrap;
 else document.documentElement.dataset.wrap='off';
 var label='wrap: '+(on?'on':'off');
 btn.textContent=label;
 btn.dataset.label=label;
}
// The caption names what the NEXT press will do, never what the last one did — a button reading
// "collapse all" that expands on click is the one thing this control must not do.
function foldLabel(btn,expands){
 var label=(expands?'expand':'collapse')+(btn.classList.contains('tbtn')?' all':'');
 btn.textContent=label;
 // Kept in step with the caption: flash() restores from dataset.label, and a stale one would put
 // "collapse" back on a button that now expands.
 btn.dataset.label=label;
 btn.classList.toggle('i-expand',expands);
 btn.classList.toggle('i-collapse',!expands);
}
// Open everything if ANY of it is still closed, otherwise close everything — so one button covers both
// directions and its next press always does the opposite of what you just watched it do.
function fold(btn){
 var scope=foldScope(btn);
 if(!scope)return;
 var all=scope.querySelectorAll('details');
 if(!all.length)return;
 var open=false;
 all.forEach(function(d){if(!d.open)open=true;});
 all.forEach(function(d){d.open=open;});
 foldLabel(btn,!open);
}
// The whole log for the toolbar button, the payload container for a per-panel one. Both name their
// scope in data-target; only the panel's has to be resolved relative to the block it sits in.
function foldScope(btn){
 var target=btn.dataset.target;
 if(btn.classList.contains('tbtn'))return document.querySelector(target);
 var owner=btn.closest('.bd, details.bk, details.pn');
 return owner?owner.querySelector(target):null;
}
function flash(btn,ok,word){
 if(btn.dataset.label===undefined)btn.dataset.label=btn.textContent;
 var label=btn.dataset.label;
 if(label)btn.textContent=ok?word:'failed';
 btn.classList.add(ok?'ok':'no');
 setTimeout(function(){
  if(label)btn.textContent=label;
  btn.classList.remove('ok','no');
 },1200);
}
function run(btn,text,name){
 if(text===null||text===undefined){flash(btn,false,'failed');return;}
 if(btn.dataset.act==='save'||btn.dataset.act==='saveraw'){
  // The renderer sniffed the payload and put its extension on the button, so a JSON body saves as
  // .json and an error page as .htm rather than everything landing as .txt.
  flash(btn,download((name||'log')+'.'+(btn.dataset.ext||'txt'),text),'saved');
  return;
 }
 copy(text).then(function(ok){flash(btn,ok,'copied');});
}
var openRaw=document.querySelector('a[data-act="openraw"]');
if(openRaw){
 if(location.protocol==='http:'||location.protocol==='https:'){
  var target=new URL(location.href);
  target.searchParams.set('raw','1');
  openRaw.href=target.toString();
 }else{
  // file:// has no server to ask, so hand the browser the embedded original instead.
  rawThen(function(original){
   if(original===null)openRaw.remove();
   else openRaw.href=URL.createObjectURL(new Blob([original],{type:'text/plain;charset=utf-8'}));
  });
 }
}
// A browser with no DecompressionStream, or an attribute that will not inflate, leaves copy and save
// pointing at nothing. Remove them once that is known rather than let them flash "failed" on click —
// the same treatment the open link gets above. On a served page the open link needs no embed at all,
// which is why it is not in this list.
RAWREADY.then(function(text){
 if(text!==null)return;
 document.querySelectorAll('[data-act="copyraw"],[data-act="saveraw"]').forEach(function(b){b.remove();});
});
// The renderer cannot know how much of a payload the tree emitted collapsed — nodes past depth 4
// start shut — so each button reads its own scope once and captions itself from what it finds. A
// scope with no folds at all (a flat body the tree declined) loses its button rather than keeping a
// control that does nothing.
document.querySelectorAll('[data-act="fold"]').forEach(function(btn){
 var scope=foldScope(btn);
 var all=scope?scope.querySelectorAll('details'):[];
 if(!all.length){btn.remove();return;}
 var closed=false;
 all.forEach(function(d){if(!d.open)closed=true;});
 foldLabel(btn,closed);
});
// The stored value was already applied in <head>; this only brings the caption into line with it.
var wrap=document.querySelector('[data-act="wrap"]');
if(wrap)setWrap(wrap,document.documentElement.dataset.wrap!=='off');
var themes=document.querySelector('.thm');
if(themes){
 themes.value=document.documentElement.dataset.theme||'';
 themes.addEventListener('change',function(){
  var value=themes.value;
  if(value)document.documentElement.dataset.theme=value;
  else delete document.documentElement.dataset.theme;
  try{localStorage.setItem('restapi-log-theme',value);}catch(e){}
 });
}
var fonts=document.querySelector('.fnt');
if(fonts){
 var stored=null;
 try{stored=JSON.parse(localStorage.getItem('restapi-log-font')||'null');}catch(e){}
 if(stored&&stored.v)fonts.value=stored.v;
 fonts.addEventListener('change',function(){
  var opt=fonts.options[fonts.selectedIndex];
  var stack=opt.getAttribute('data-stack')||'';
  var href=opt.getAttribute('data-href')||'';
  if(stack)document.documentElement.style.setProperty('--mono',stack);
  else document.documentElement.style.removeProperty('--mono');
  // A web font costs a request, so its stylesheet is injected on selection and only once.
  if(href&&!document.querySelector('link[data-font="'+opt.value+'"]')){
   var link=document.createElement('link');
   link.rel='stylesheet';link.href=href;link.setAttribute('data-font',opt.value);
   document.head.appendChild(link);
  }
  try{localStorage.setItem('restapi-log-font',JSON.stringify({v:opt.value,stack:stack,href:href}));}catch(e){}
 });
}
document.addEventListener('click',function(e){
 var target=e.target;
 if(!target||!target.closest)return;
 // "button.tbtn", not ".tbtn": "open as raw" is an <a> and must be left to the browser. Matching it
 // here would preventDefault() its navigation and then fall through to the copy branch — which is
 // precisely what it did.
 // The URL reads as a link, so it behaves like one thing you can act on directly: clicking the text
 // copies it. Checked before the buttons because a .ur inside a <summary> would otherwise reach the
 // <details> and toggle the block instead.
 var url=target.closest('.ur');
 if(url){
  e.preventDefault();e.stopPropagation();
  copy(url.textContent).then(function(ok){mark(url,ok);});
  return;
 }
 var btn=target.closest('.hc, .cp, button.tbtn');
 if(!btn)return;
 // The section buttons live inside <summary>; without this the click would also toggle the section.
 e.preventDefault();e.stopPropagation();
 // Ahead of the class branches below: a fold button exists in both flavours — .tbtn in the toolbar
 // and .cp beside copy/save — and either would otherwise fall into a copy branch.
 if(btn.dataset.act==='fold'){fold(btn);return;}
 if(btn.dataset.act==='wrap'){
  var on=document.documentElement.dataset.wrap==='off';
  setWrap(btn,on);
  try{localStorage.setItem('restapi-log-wrap',on?'on':'off');}catch(e){}
  return;
 }
 if(btn.dataset.act==='headers'){
  var block=headers(btn);
  if(block===null)return;
  copy(block).then(function(ok){flash(btn,ok,'copied');});
  return;
 }
 if(btn.classList.contains('hc')){
  var text=header(btn);
  if(text===null)return;
  copy(text).then(function(ok){flash(btn,ok,'copied');});
  return;
 }
 if(btn.classList.contains('tbtn')){rawThen(function(t){run(btn,t,btn.dataset.file);});return;}
 run(btn,section(btn),btn.dataset.file);
});
})();
""";
}
