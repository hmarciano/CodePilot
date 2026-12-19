const content=document.querySelector('#content');
const labels={chat:'Code zoeken',snippets:'Codebibliotheek',knowledge:'Kennisbank',observer:'Meekijken',roblox:'Roblox & MCP',admin:'Beheer'};
let state={loreName:'CodePilot',theme:'light',supabaseReady:false},view='chat',busy=false,observer={active:false},google={active:false};
const messages=[];
const esc=value=>String(value??'').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
function toast(message){
  const el=document.querySelector('#toast');el.textContent=message;el.style.display='block';
  clearTimeout(toast.timer);toast.timer=setTimeout(()=>el.style.display='none',4500);
}
async function api(path,method='GET',body){
  const response=await fetch('/api/'+path,{method,headers:{'Content-Type':'application/json'},body:body===undefined?undefined:JSON.stringify(body)});
  const result=await response.json();if(!response.ok)throw new Error(result.error||'Er ging iets mis.');return result;
}
async function refresh(){
  state=await api('state');
  document.querySelector('#brand-name').textContent=state.loreName;
  document.title=state.loreName+' Studio';applyTheme(state.theme);updateStatus();
}
function applyTheme(theme){
  document.documentElement.dataset.theme=theme==='dark'?'dark':'light';
  document.querySelector('#theme-toggle').textContent=theme==='dark'?'Licht thema':'Donker thema';
}
document.querySelector('#theme-toggle').onclick=async()=>{
  const theme=state.theme==='dark'?'light':'dark';
  try{await api('theme','POST',{theme});state.theme=theme;applyTheme(theme);}catch(error){toast(error.message);}
};
function go(next){
  view=next;document.querySelector('#crumb').textContent=labels[next];
  document.querySelectorAll('nav button').forEach(b=>b.classList.toggle('active',b.dataset.view===next));
  render();window.scrollTo(0,0);
}
document.querySelectorAll('nav button').forEach(b=>b.onclick=()=>go(b.dataset.view));
const updatesDialog=document.querySelector('#updates-dialog');
const updatesButton=document.querySelector('#updates-button');
function displayUpdates(update){
  updatesButton.dataset.ready=String(update.ready);
  updatesButton.title=update.ready?'Update staat klaar':'Updates controleren';
  updatesButton.setAttribute('aria-label',updatesButton.title);
  updatesButton.querySelector('.update-dot').hidden=!update.ready;
  document.querySelector('#updates-status').textContent=update.status;
  document.querySelector('#updates-check').disabled=update.busy||update.ready;
  document.querySelector('#updates-restart').hidden=!update.ready;
  const detail=document.querySelector('#update-status');if(detail)detail.textContent=update.status;
}
async function refreshUpdates(check=false){
  const update=await api(check?'updates/check':'updates',check?'POST':'GET',check?{}:undefined);
  displayUpdates(update);
}
async function checkFromDialog(){
  document.querySelector('#updates-check').disabled=true;
  try{await refreshUpdates(true);}catch(error){document.querySelector('#updates-status').textContent=error.message;document.querySelector('#updates-check').disabled=false;}
}
updatesButton.onclick=()=>{if(!updatesDialog.open)updatesDialog.showModal();checkFromDialog();};
document.querySelector('#updates-close').onclick=()=>updatesDialog.close();
document.querySelector('#updates-check').onclick=checkFromDialog;
document.querySelector('#updates-restart').onclick=()=>{
  if(window.chrome?.webview){
    document.querySelector('#updates-restart').disabled=true;
    document.querySelector('#updates-status').textContent='CodePilot herstarten…';
    window.chrome.webview.postMessage({type:'restart-for-update'});
  }else document.querySelector('#updates-status').textContent='Sluit CodePilot en open het opnieuw om de update te installeren.';
};
if(window.chrome?.webview)window.chrome.webview.addEventListener('message',e=>{
  if(e.data.type==='update-restart-error'){
    document.querySelector('#updates-status').textContent=e.data.message;
    document.querySelector('#updates-restart').disabled=false;
  }
  if(e.data.type==='run-result'){
    document.querySelector('#run-output').textContent=e.data.output;
    document.querySelector('#output-dialog').showModal();
  }
});
function updateStatus(){
  const status=document.querySelector('#status');
  status.classList.toggle('online',state.supabaseReady);
  status.innerHTML='<i></i>'+(state.supabaseChecking?'Verbinding controleren':!state.supabaseReady?'Niet verbonden':observer.active||google.active?'Meekijken actief':'Supabase verbonden');
}
async function updateObserver(){
  try{await refreshUpdates();}catch{}
  try{
    const connection=await api('connection');
    if(state.supabaseReady!==connection.ready || state.supabaseChecking!==connection.checking || state.supabaseMessage!==connection.message){
      await refresh();render();
    }
    observer=await api('observer');updateStatus();
    const detail=document.querySelector('#observer-status');
    if(detail)detail.textContent=observer.status+(observer.title?' · '+observer.title:'');
    google=await api('google-observer');
    const googleDetail=document.querySelector('#google-status');
    if(googleDetail)googleDetail.textContent=google.status;
    updateStatus();
  }catch{}
}
function connectNotice(){
  return '<div class="panel"><h3>Verbind je online database</h3><p class="muted">Gebruik de gedeelde installer of vul je Supabase Publishable key in bij Beheer.</p><button class="primary" id="open-admin">Naar Beheer</button></div>';
}
function bindNotice(){const button=document.querySelector('#open-admin');if(button)button.onclick=()=>go('admin');}
function renderChat(){
  content.innerHTML='<div class="hero"><div class="eyebrow">'+esc(state.loreName)+' STUDIO</div><h1>Zoek in jouw code</h1><p>Doorzoek je online kennisbank en bewaarde code uit je editor.</p></div>'+
    (!state.supabaseReady?connectNotice():'')+
    '<div class="row"><h2>Zoekgeschiedenis</h2><button class="secondary" id="clear">Geschiedenis wissen</button></div>'+
    '<div class="messages">'+messages.map(m=>'<div class="message '+(m.role==='user'?'user':'')+'"><b>'+(m.role==='user'?'Jij':esc(state.loreName))+'</b><div class="message-text">'+esc(m.content)+'</div></div>').join('')+'</div>'+
    '<form class="panel composer" id="search-form"><textarea id="query" required maxlength="20000" placeholder="Zoek bijvoorbeeld naar een functie of typ: laatste code" '+(!state.supabaseReady?'disabled':'')+'></textarea><div class="row"><small class="muted">Enter zoekt · Shift+Enter nieuwe regel</small><button class="primary" '+(!state.supabaseReady?'disabled':'')+'>Zoeken ↑</button></div></form>'+
    '<p class="muted">CodePilot zoekt bestaande voorbeelden. Deze versie genereert geen nieuwe code met een AI-model. De zoekgeschiedenis blijft alleen tijdens deze sessie zichtbaar.</p>';
  bindNotice();
  document.querySelector('#clear').onclick=()=>{messages.length=0;renderChat();};
  const form=document.querySelector('#search-form'),input=document.querySelector('#query');
  input.onkeydown=e=>{if(e.key==='Enter'&&!e.shiftKey&&!e.isComposing){e.preventDefault();form.requestSubmit();}};
  form.onsubmit=async e=>{
    e.preventDefault();if(busy||!input.value.trim())return;busy=true;
    const text=input.value.trim(),button=form.querySelector('button');button.disabled=true;
    try{
      const response=await fetch('/api/chat-stream',{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify({prompt:text})});
      const raw=await response.text();let answer='';
      for(const line of raw.split('\n').filter(Boolean)){const item=JSON.parse(line);if(item.error)throw new Error(item.error);answer+=item.delta||'';if(item.learning)toast(item.learning);}
      messages.push({role:'user',content:text},{role:'assistant',content:answer});
      if(view==='chat')renderChat();
    }catch(error){toast(error.message);}finally{busy=false;button.disabled=false;}
  };
}
async function renderSnippets(){
  content.innerHTML='<h1 class="page-title">Codebibliotheek</h1><p class="muted">Fragmenten staan in je online kennisbank.</p>'+
    (!state.supabaseReady?connectNotice():'')+
    '<form class="panel form" id="snippet-form"><label>Naam<input id="snippet-title" required maxlength="120"></label>'+
    '<label>Programmeertaal<input id="snippet-language" value="C#" required maxlength="40"></label>'+
    '<label>Code<textarea id="snippet-code" rows="6" required></textarea></label><div class="row"><button class="primary" '+(!state.supabaseReady?'disabled':'')+'>Bewaren</button><button type="button" class="secondary" id="run-csharp">▶ C# uitvoeren</button></div></form><div id="snippet-list"></div>';
  bindNotice();
  document.querySelector('#snippet-form').onsubmit=async e=>{
    e.preventDefault();try{await api('snippets','POST',{title:document.querySelector('#snippet-title').value,language:document.querySelector('#snippet-language').value,code:document.querySelector('#snippet-code').value});if(view==='snippets')renderSnippets();toast('Fragment online bewaard.');}catch(error){toast(error.message);}
  };
  const run=()=>{
    const language=document.querySelector('#snippet-language').value.trim(),code=document.querySelector('#snippet-code').value;
    if(!/^(c#|csharp|cs)$/i.test(language)){toast('Uitvoeren ondersteunt C#.');return;}
    if(!code.trim())return;
    if(!window.chrome?.webview){toast('Uitvoeren werkt in de Windows-app.');return;}
    window.chrome.webview.postMessage({type:'run',code});toast('C# wordt uitgevoerd…');
  };
  document.querySelector('#run-csharp').onclick=run;
  document.querySelector('#snippet-code').onkeydown=e=>{if(e.ctrlKey&&e.key==='Enter'){e.preventDefault();run();}};
  if(!state.supabaseReady)return;
  try{
    const data=await api('snippets');if(view!=='snippets')return;
    const list=document.querySelector('#snippet-list');
    list.innerHTML=data.snippets.map(s=>'<article class="panel"><div class="row"><h3>'+esc(s.title)+'</h3><span class="muted">'+esc(s.language)+'</span></div><pre class="snippet-code">'+esc(s.code)+'</pre><button class="secondary remove-snippet" data-id="'+esc(s.id)+'">Verwijderen</button></article>').join('');
    list.querySelectorAll('.remove-snippet').forEach(b=>b.onclick=async()=>{
      if(!confirm('Fragment verwijderen?'))return;
      try{await api('snippets/'+b.dataset.id,'DELETE');if(view==='snippets')renderSnippets();}catch(e){toast(e.message);}
    });
  }catch(error){toast(error.message);}
}
async function renderKnowledge(){
  content.innerHTML='<h1 class="page-title">Kennisbank</h1><p class="muted">Je online voorbeelden en herkende code.</p>';
  if(!state.supabaseReady){content.insertAdjacentHTML('beforeend',connectNotice());bindNotice();return;}
  content.insertAdjacentHTML('beforeend','<form class="panel form" id="knowledge-add"><h3>Voorbeeld toevoegen</h3><label>Onderwerp<input id="question" required maxlength="20000"></label>'+
    '<label>Code of uitleg<textarea id="answer" required rows="5" maxlength="40000"></textarea></label><button class="primary">Toevoegen</button></form><div id="knowledge-list"></div>');
  document.querySelector('#knowledge-add').onsubmit=async e=>{
    e.preventDefault();try{await api('knowledge/add','POST',{question:document.querySelector('#question').value,answer:document.querySelector('#answer').value});if(view==='knowledge')renderKnowledge();toast('Voorbeeld online toegevoegd.');}catch(error){toast(error.message);}
  };
  try{
    const data=await api('knowledge');if(view!=='knowledge')return;
    const list=document.querySelector('#knowledge-list');
    list.innerHTML='<h2>Recente voorbeelden</h2>'+(data.entries.length?data.entries.map(k=>'<article class="panel"><h3>'+esc(k.title)+'</h3><small class="muted">'+esc(k.source)+'</small><pre class="snippet-code">'+esc(k.content)+'</pre><button class="secondary remove-knowledge" data-id="'+esc(k.id)+'">Verwijderen</button></article>').join(''):'<div class="panel empty">Nog geen voorbeelden.</div>');
    list.querySelectorAll('.remove-knowledge').forEach(b=>b.onclick=async()=>{
      if(!confirm('Dit voorbeeld verwijderen?'))return;
      try{await api('knowledge/delete','POST',{id:b.dataset.id});if(view==='knowledge')renderKnowledge();}catch(e){toast(e.message);}
    });
  }catch(error){toast(error.message);}
}
async function renderObserver(){
  content.innerHTML='<h1 class="page-title">Meekijken</h1><p class="muted">Kies een code-editor. CodePilot leest alleen het gekozen venster wanneer dat vooraan staat.</p>'+
    (!state.supabaseReady?connectNotice():'')+
    '<div class="panel form"><h3>Codevenster kiezen</h3><label>Geopende editors<select id="editor-window"><option value="">Ververs de lijst</option></select></label>'+
    '<div class="row"><button class="secondary" id="refresh-windows">Ververs lijst</button><button class="primary" id="start-observer" '+(!state.supabaseReady?'disabled':'')+'>Start meekijken</button><button class="secondary" id="stop-observer">Stop</button></div>'+
    '<p id="observer-status" class="muted"></p></div>'+
    '<div class="panel"><h3>Wat wordt bewaard?</h3><p>Herkende tekst uit het gekozen venster wordt naar je Supabase-tabel gestuurd. Screenshots worden niet bewaard. Discord-vensters en tekst met het woord Discord worden overgeslagen.</p>'+
    '<p class="muted">Start alleen voor code die je online mag delen. Windows OCR kan code verkeerd herkennen.</p></div>'+
    '<div class="panel form"><h3>Google-zoekresultaten</h3><p class="muted">Open een Google-resultatenpagina in Chrome, Edge, Firefox, Brave, Opera of Vivaldi. Kies het venster en start zelf het meekijken.</p>'+
    '<label>Google-venster<select id="google-window"><option value="">Ververs de lijst</option></select></label>'+
    '<div class="row"><button class="secondary" id="google-refresh">Ververs lijst</button><button class="primary" id="google-start" '+(!state.supabaseReady?'disabled':'')+'>Start Google-meekijken</button><button class="secondary" id="google-stop">Stop</button></div>'+
    '<p id="google-status" class="muted"></p><p class="muted">Zichtbare zoekresultaten worden als tekst naar Supabase gestuurd. Andere pagina’s worden overgeslagen. Resultaten met het woord Discord worden overgeslagen. OCR kan tekst missen. De resultaten zijn ongetoetste voorbeelden.</p></div>';
  bindNotice();
  const select=document.querySelector('#editor-window');
  async function windows(){
    try{
      const data=await api('observer/windows');
      select.innerHTML='<option value="">Kies een editor</option>'+data.windows.map(w=>'<option value="'+esc(w.id)+'">'+esc(w.title)+'</option>').join('');
      if(!data.windows.length)toast('Geen ondersteund codevenster gevonden.');
    }catch(error){toast(error.message);}
  }
  document.querySelector('#refresh-windows').onclick=windows;
  document.querySelector('#start-observer').onclick=async()=>{
    if(!select.value){toast('Kies eerst een codevenster.');return;}
    try{await api('observer/start','POST',{id:select.value});await updateObserver();toast('Ga naar je gekozen codevenster.');}catch(e){toast(e.message);}
  };
  document.querySelector('#stop-observer').onclick=async()=>{
    try{await api('observer/stop','POST',{});await updateObserver();toast('Meekijken gestopt.');}catch(e){toast(e.message);}
  };
  const googleSelect=document.querySelector('#google-window');
  async function googleWindows(){
    try{
      const data=await api('google-observer/windows');
      googleSelect.innerHTML='<option value="">Kies een Google-venster</option>'+data.windows.map(w=>'<option value="'+esc(w.id)+'">'+esc(w.title)+'</option>').join('');
      if(!data.windows.length)toast('Open eerst een Google-resultatenpagina.');
    }catch(error){toast(error.message);}
  }
  document.querySelector('#google-refresh').onclick=googleWindows;
  document.querySelector('#google-start').onclick=async()=>{
    if(!googleSelect.value){toast('Kies eerst een Google-venster.');return;}
    try{await api('google-observer/start','POST',{id:googleSelect.value});await updateObserver();toast('Google-meekijken gestart.');}catch(error){toast(error.message);}
  };
  document.querySelector('#google-stop').onclick=async()=>{
    try{await api('google-observer/stop','POST',{});await updateObserver();toast('Google-meekijken gestopt.');}catch(error){toast(error.message);}
  };
  await updateObserver();await windows();
}
function renderAdmin(){
  content.innerHTML='<h1 class="page-title">Beheer</h1><div class="panel"><h3>CodePilot Studio</h3><p class="muted">Wissel tussen licht en donker via de knop bovenaan.</p></div>'+
    '<div class="panel form"><h3>Updates</h3><p class="muted" id="update-status">Laden…</p>'+
    '<div class="row"><button class="secondary" id="check-updates">Controleer updates</button><button class="primary" id="publish-update">Publiceer via GitHub</button></div>'+
    '<p class="muted">Nieuwe releases komen uit hmarciano/CodePilot. Upload de releasebestanden via GitHub. Gebruikers kunnen daarna CodePilot opnieuw starten om een gedownloade update toe te passen.</p></div>'+
    '<div class="panel form"><div class="row"><h3>Online database</h3><span class="connection-badge '+(state.supabaseReady?'connected':'')+'">'+(state.supabaseReady?'Verbonden':'Nog niet verbonden')+'</span></div>'+
    '<label>Vast Supabase-project<input readonly value="'+esc(state.supabaseUrl)+'"></label><p class="muted">Tabel · lore_knowledge</p>'+
    (state.supabaseChecking?'<p class="muted">Opgeslagen verbinding wordt gecontroleerd…</p>':state.supabaseReady?'<button class="secondary" id="disconnect">Verbinding tijdelijk verbreken</button>':
      '<form class="form" id="connect-form"><label>Publishable key<input id="publishable-key" required autocomplete="off" placeholder="sb_publishable_…"></label>'+
      '<button class="primary">Testen en bewaren</button><small class="muted">Na een geslaagde test wordt de Publishable key op dit apparaat bewaard.</small></form>')+
    (state.supabaseMessage?'<p class="muted">'+esc(state.supabaseMessage)+'</p><button class="secondary" id="retry-connection">Opgeslagen verbinding opnieuw proberen</button>':'')+
    '<p class="muted">Voor alle gebruikers maak je in de installatiewizard een gedeelde installer. Die stelt de verbinding automatisch in. Tijdelijk verbreken geldt tot de volgende start.</p></div>'+
    '<div class="panel form"><h3>Leren van zoekvragen</h3><label class="check"><input type="checkbox" id="learn" '+(state.learning?'checked':'')+' '+(!state.supabaseReady?'disabled':'')+'> Koppel zoekvragen automatisch aan het best passende voorbeeld</label>'+
    '<p class="muted">Hiermee worden vragen en gevonden code online bewaard als nieuwe voorbeelden. Een verkeerde match kan zo ook worden bewaard. Je kunt voorbeelden verwijderen in de kennisbank. Deze optie staat na opnieuw starten uit.</p></div>'+
    (state.legacyCount?'<div class="panel"><h3>Bestaande lokale voorbeelden</h3><p>'+esc(state.legacyCount)+' voorbeelden kunnen worden gekopieerd naar Supabase. De lokale exemplaren blijven staan.</p><button class="secondary" id="import" '+(!state.supabaseReady?'disabled':'')+'>Kopieer naar Supabase</button></div>':'');
  document.querySelector('#check-updates').onclick=async()=>{
    try{await refreshUpdates(true);}catch(error){toast(error.message);}
  };
  document.querySelector('#publish-update').onclick=()=>{
    if(window.chrome?.webview)window.chrome.webview.postMessage({type:'publish-release'});
    else toast('Open GitHub Releases voor hmarciano/CodePilot.');
  };
  api('updates').then(update=>{const el=document.querySelector('#update-status');if(el)el.textContent=update.status;}).catch(error=>toast(error.message));
  const connect=document.querySelector('#connect-form');
  if(connect)connect.onsubmit=async e=>{
    e.preventDefault();const button=connect.querySelector('button');button.disabled=true;
    try{const result=await api('connection','POST',{key:document.querySelector('#publishable-key').value});await refresh();render();toast(result.saved?'Supabase is verbonden en bewaard.':'Verbonden, maar lokaal bewaren is mislukt.');}catch(error){toast(error.message);button.disabled=false;}
  };
  const disconnect=document.querySelector('#disconnect');
  if(disconnect)disconnect.onclick=async()=>{
    try{await api('connection','DELETE');await refresh();await updateObserver();render();toast('Verbinding verbroken.');}catch(error){toast(error.message);}
  };
  const retry=document.querySelector('#retry-connection');
  if(retry)retry.onclick=async()=>{
    try{await api('connection/retry','POST',{});await refresh();render();}catch(error){toast(error.message);}
  };
  document.querySelector('#learn').onchange=async e=>{
    const box=e.target;
    try{await api('learning','POST',{enabled:box.checked});await refresh();toast(box.checked?'Leren ingeschakeld.':'Leren uitgeschakeld.');}
    catch(error){box.checked=!box.checked;toast(error.message);}
  };
  const copy=document.querySelector('#import');
  if(copy)copy.onclick=async()=>{
    if(!confirm('Kopieer de lokale voorbeelden naar je Supabase-tabel?'))return;
    copy.disabled=true;
    try{const result=await api('knowledge/import','POST',{});toast(result.ok?'Gekopieerd: '+result.added+'. Overgeslagen: '+result.skipped: 'Gekopieerd: '+result.added+'. '+result.error);}catch(error){toast(error.message);}finally{copy.disabled=false;}
  };
}
async function renderRoblox(){
  content.innerHTML='<h1 class="page-title">Roblox &amp; MCP</h1><p class="muted">Verbind CodePilot met de ingebouwde MCP-server van Roblox Studio.</p>'+
    '<div class="panel form"><h3>Roblox Studio</h3><p class="muted">Open Studio, ga naar Assistant → … → MCP Servers en zet Enable Studio as MCP server aan.</p>'+
    '<div class="row"><button id="roblox-connect" class="primary">Verbinden</button><button id="roblox-disconnect" class="secondary">Verbreken</button></div>'+
    '<p class="muted" id="roblox-status">Laden…</p><div id="roblox-tools"></div></div>'+
    '<div class="panel form"><h3>CodePilot als MCP-server</h3><p class="muted">Gebruik deze configuratie in een andere MCP-client. De server gebruikt de op dit apparaat bewaarde Publishable key voor kennis zoeken.</p>'+
    '<textarea id="mcp-config" readonly rows="8"></textarea><button class="secondary" id="copy-mcp">Kopieer configuratie</button></div>';
  const status=document.querySelector('#roblox-status'),toolsArea=document.querySelector('#roblox-tools');
  const config=document.querySelector('#mcp-config');
  function show(data){
    if(view!=='roblox')return;
    status.textContent=data.connected?'Verbonden met Roblox MCP':'Niet verbonden';
    document.querySelector('#roblox-connect').disabled=!!data.connected;
    document.querySelector('#roblox-disconnect').disabled=!data.connected;
    if(!data.connected){toolsArea.innerHTML='';return;}
    const tools=data.tools||[];
    if(!tools.length){toolsArea.textContent='Geen ondersteunde leesfuncties gevonden.';return;}
    toolsArea.innerHTML='<label>Studio-functie<select id="roblox-tool">'+tools.map(t=>'<option value="'+esc(t.name)+'">'+esc(t.name)+'</option>').join('')+'</select></label>'+
      '<pre class="snippet-code mcp-schema" id="roblox-schema"></pre><label>Argumenten als JSON<textarea id="roblox-args" rows="4">{}</textarea></label>'+
      '<button class="primary" id="roblox-call">Voer leesfunctie uit</button><pre class="snippet-code mcp-result" id="roblox-result"></pre>';
    toolsArea.classList.add('form');
    const select=document.querySelector('#roblox-tool');
    function schema(){
      const tool=tools.find(t=>t.name===select.value);
      document.querySelector('#roblox-schema').textContent=JSON.stringify(tool?.inputSchema||{},null,2);
      document.querySelector('#roblox-args').value='{}';
    }
    select.onchange=schema;schema();
    document.querySelector('#roblox-call').onclick=async()=>{
      try{
        const args=JSON.parse(document.querySelector('#roblox-args').value);
        if(!args||Array.isArray(args)||typeof args!=='object')throw new Error('Gebruik een JSON-object.');
        const reply=await api('roblox/call','POST',{name:select.value,arguments:args});
        document.querySelector('#roblox-result').textContent=JSON.stringify(reply.result,null,2);
      }catch(error){toast(error.message);}
    };
  }
  async function reload(){
    try{
      const data=await api('roblox');if(view!=='roblox')return;
      config.value=JSON.stringify({mcpServers:{CodePilot:{command:data.executable,args:['--mcp-server']}}},null,2);
      show(data);
    }catch(error){toast(error.message);}
  }
  document.querySelector('#roblox-connect').onclick=async()=>{
    status.textContent='Verbinden…';
    try{await api('roblox/connect','POST',{});await reload();}catch(error){status.textContent=error.message;toast(error.message);}
  };
  document.querySelector('#roblox-disconnect').onclick=async()=>{
    try{await api('roblox/disconnect','POST',{});await reload();}catch(error){toast(error.message);}
  };
  document.querySelector('#copy-mcp').onclick=async()=>{
    try{await navigator.clipboard.writeText(config.value);toast('Configuratie gekopieerd.');}
    catch{config.focus();config.select();toast('Selecteer en kopieer de configuratie.');}
  };
  await reload();
}
function render(){
  if(view==='chat')renderChat();else if(view==='snippets')renderSnippets();else if(view==='knowledge')renderKnowledge();
  else if(view==='observer')renderObserver();else if(view==='roblox')renderRoblox();else renderAdmin();
}
try{await refresh();render();await updateObserver();setInterval(updateObserver,3000);}catch(error){content.textContent=error.message;}
