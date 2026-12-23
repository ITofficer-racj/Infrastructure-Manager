(()=>{
const root=document.getElementById('inventory'),s=JSON.parse(root.dataset.state),db=s.body,list=s.servers;
const current=list.find(x=>x.Id===s.id),edit=s.admin&&!current?.Archived;
const token=document.querySelector('input[name=__RequestVerificationToken]').value;
const el=(tag,txt,cls)=>{const n=document.createElement(tag);if(txt!=null)n.textContent=txt;if(cls)n.className=cls;return n};
function btn(text,handler,cls){let b=el('button',text,cls);b.type='button';b.onclick=handler;return b}
function link(text,path){let a=el('a',text,'link');a.href=path;return a}
function group(cls,...nodes){let d=el('div',null,cls);d.append(...nodes);return d}
const msg=el('div',null);msg.id='feedback';msg.setAttribute('role','status');
function warn(text){msg.textContent=text;if(text)msg.scrollIntoView({block:'nearest'})}
let dirty=false,busy=false;
async function post(path,values){
 const form=new FormData();form.append('__RequestVerificationToken',token);
 Object.entries(values).forEach(([k,v])=>form.append(k,v));
 const r=await fetch('/servers/'+path,{method:'POST',body:form});
 if(r.redirected||!r.ok){throw new Error(r.redirected?'Session expired. Sign in again.':r.status===400?(await r.text()).slice(0,180)||'Check the values.':r.status===409?'Record changed. Reload to continue.':'Unable to complete this request. Check access and session.')}
 return r;
}
const serverLink=x=>link(x.Label,'/servers/'+x.Id);
if(s.id===0){
 const actions=group('actions');if(s.admin)actions.append(link('+ Add server','/servers/-1'));
 root.append(el('small','INFRASTRUCTURE'),group('spread',el('h1','Servers'),actions));
 const tabs=group('pills'),search=el('input'),box=el('section',null,'scroll');
 search.type='search';search.placeholder='Search name, IP, OS or role';search.setAttribute('aria-label','Search servers');
 root.append(group('spread',tabs,search),box);
 if(s.admin)root.insertBefore(link('Bulk delete','/manage?kind=server'),box);
 let filter='All servers';
 function render(){
  tabs.replaceChildren();
  for(const item of ['All servers','Physical','VM',...(s.admin?['Archived']:[])]){
   const num=list.filter(x=>item==='Archived'?x.Archived:!x.Archived&&(item==='All servers'||x.type===item)).length;
   tabs.append(btn(({VM:'Virtual machines'})[item]||item,()=>{filter=item;render()},filter===item?'picked':''));
   tabs.lastChild.append(' · '+num);
  }
  const table=el('table'),head=el('tr');for(const title of ['Server','Type','IP address','Operating system','Host','Roles'])head.append(el('th',title));
  if(s.admin)head.append(el("th","Actions"));
  table.append(head);
  for(const x of list){
   if(filter==='Archived'?!x.Archived:x.Archived||filter!=='All servers'&&x.type!==filter)continue;
   const host=list.find(h=>String(h.Id)===x.host);
   if(![x.Label,x.type,x.ip,x.os,x.location,x.roles,host?.Label].join(' ').toLowerCase().includes(search.value.toLowerCase().trim()))continue;
   const tr=el('tr');for(const v of [serverLink(x),x.type,x.ip,x.os,host?serverLink(host):'',x.roles]){
    const td=el('td');td.append(v||'—');tr.append(td);
   }
   if(s.admin){const cell=el('td');cell.append(link(x.Archived?'Manage':'Delete',(x.Archived?'/recycle':'/manage')+'?pick=server-'+x.Id));tr.append(cell)}
   table.append(tr);
  }
  box.replaceChildren(table);
  if(table.rows.length===1)box.append(el('div',list.length?'No matching servers.':'No servers yet.','empty'));
 }
 search.oninput=render;render();return;
}
const stored=new Set(Object.values(db).flat().flatMap(r=>Object.keys(r.Values).filter(k=>r.Values[k]==='stored').map(k=>r.Key+k)));
const fresh=()=>({Key:crypto.randomUUID().replaceAll('-',''),Values:{}});
for(const name of Object.keys(s.fields)){
 db[name]??=[];
 if(s.single.includes(name)&&name!=='Replication'&&!db[name].length)db[name].push(fresh());
}
let tab='Overview';
const top=group('actions'),nav=el('section',null,'subtabs'),pane=el('div'),overview=db.Overview[0].Values;
if(edit)top.append(btn('Save server',save),el('span','Saves all tabs','muted'));
if(s.admin&&current)top.append(link(current.Archived?'Restore / Delete permanently':'Delete',(current.Archived?'/recycle':'/manage')+'?pick=server-'+s.id));
root.append(link('← All servers','/servers'),group('spread',el('h1',current?.Label||'New server'),top),msg,group('servergrid',nav,pane));
addEventListener('beforeunload',e=>{if(dirty){e.preventDefault();e.returnValue=''}});
async function save(){
 if(busy)return;
 busy=true;msg.textContent='';imgrSave.busy(root,true);
 try{
  const body=structuredClone(db);
  for(const [name,rows] of Object.entries(body)){
   if(name==='Replication'&&overview.Type!=='VM'){delete body[name];continue}
   for(const row of rows)for(const f of s.fields[name].split('|')){
    const [key,kind]=f.split(':');if(kind==='secret'&&row.Values[key]==='stored')row.Values[key]='keep';
   }
  }
  const result=await imgrSave.record('/servers',s,body,token);
  dirty=false;
  if(s.id<=0){
   imgrSave.move('/servers'+'/'+result.id+'#'+encodeURIComponent(tab));
   return;
  }
  // A hash change alone does not load a new document. Advance the version here.
  imgrSave.accept(s,db,body,stored,result);
  const label=overview['Server name']||'Server #'+s.id;
  root.querySelector('h1').textContent=label;
  const y=window.scrollY;
  render();window.scrollTo(0,y);imgrSave.ok();
 }catch(e){imgrSave.error(e)}finally{busy=false;imgrSave.busy(root,false)}
}
function labelOf(k,r){return r.Values[s.fields[k].split('|')[0].split(':')[0]]||k+' #'+(db[k].indexOf(r)+1)}
function selections(kind){
 if(kind==='license')return list.filter(x=>x.Id!==s.id).flatMap(x=>x.licenses.map(d=>[d.Key,x.Label+' / '+(d.name||'Untitled')]));
 if(kind==='host')return list.filter(x=>x.Id!==s.id&&x.type==='Physical').map(x=>[x.Id,x.Label+(x.Archived?' (archived)':'')]);
 if(kind==='database')return [...db.Databases.map(r=>[r.Key,'This server / '+labelOf('Databases',r)]),...list.filter(x=>x.Id!==s.id).flatMap(x=>x.databases.map(d=>[d.Key,x.Label+' / '+(d.name||'Untitled')]))];
 const groups=kind==='target'?['Applications','IIS sites','SQL instances','Databases']:kind==='app'?['Applications','IIS sites']:Object.hasOwn(db,kind)?[kind]:[];
 if(groups.length)return groups.flatMap(k=>db[k].map(r=>[r.Key,k+' / '+labelOf(k,r)]));
 if(kind.includes(','))return kind.split(',').map(k=>[k,k]);
 return null;
}
function secret(row,key){
 const wrap=el('div'),label=el('label',key),inp=el('input'),val=row.Values[key]||'';
 inp.type='password';inp.autocomplete='new-password';inp.maxLength=4096;
 inp.placeholder=val==='stored'?'Saved · type to replace':'Optional';
 if(val.startsWith('new:'))inp.value=val.slice(4);
 inp.oninput=()=>{row.Values[key]=inp.value?'new:'+inp.value:stored.has(row.Key+key)?'stored':'';dirty=true};
 label.append(inp);wrap.append(label);
 const controls=group('line');wrap.append(controls);
 if(val==='stored'){
  const out=el('output',null,'subtitle');
  for(const action of ['Show','Copy'])controls.append(btn(action,async()=>{
   if(action==='Show'&&out.textContent){out.textContent='';return}
   try{
    if(inp.value){warn('Save changes before requesting a stored value.');return}
    const {value}=await (await post('secret',{id:s.id,row:row.Key,field:key,actionName:action.toLowerCase()})).json();
    if(action==='Copy'){await navigator.clipboard.writeText(value);warn('Copied to the clipboard.')}
    else{out.textContent=value;setTimeout(()=>out.textContent='',15000)}
   }catch(e){warn(e.message)}
  },'link'));
  controls.append(btn('Clear',()=>{if(confirm('Remove this value on save?')){stored.delete(row.Key+key);row.Values[key]='';dirty=true;render()}},'link danger'));
  wrap.append(out);
 }
 return wrap;
}
function field(row,spec){
 const [key,kind='']=spec.split(':'),v=row.Values,value=v[key]||'';
 if(kind==='secret')return edit?secret(row,key):null;
 if(key==='Host'&&v.Type!=='VM'||key==='Warranty expiry'&&v['Under warranty']!=='yes'||key==='License expiry'&&v.Perpetual==='yes')return null;
 if(tab==='Hardware'&&(overview.Type==='VM'&&!['vCPU','RAM (GB)'].includes(key)||overview.Type==='Physical'&&key==='vCPU'))return null;
 const label=el('label',key),options=selections(kind);
 const inp=el(options?'select':kind==='long'?'textarea':'input');
 if(options){
  inp.add(new Option(kind==='target'?'Server':'—',''));
  for(const [val,title] of options)inp.add(new Option(title,val));
  if(value&&!options.some(([val])=>String(val)===value))inp.add(new Option('Unavailable link',value));
 }else if(kind==='date')inp.type='date';
 else if(kind==='long')label.className='wide';
 else if(kind==='roles')inp.placeholder='Multiple roles, separated by commas';
 if(kind==='check'){
  inp.type='checkbox';inp.checked=value==='yes';label.prepend(inp);
 }else{inp.value=value;label.append(inp)}
 inp.disabled=!edit;
 inp.oninput=()=>{
  if(tab==='Overview'&&key==='Type'&&v.Type==='VM'&&inp.value!=='VM'){
   if((v.Host||db.Replication.length)&&!confirm('Changing type clears the host and replication settings on save.')){inp.value='VM';return}
   v.Host='';db.Replication=[];
  }
  v[key]=kind==='check'?(inp.checked?'yes':''):inp.value;dirty=true;
  if(kind==='check'||(tab==='Overview'&&key==='Type'))render();
 };
 if(key==='Warranty expiry'){
   const now=new Intl.DateTimeFormat('sv-SE',{timeZone:'UTC'}).format(new Date());
   const days=Math.round((Date.parse(value)-Date.parse(now))/86400000);
   label.append(el('div',value?(days<0?(-days)+' days overdue':days+' days left'):'Missing date','muted'));
 }
 if(kind==='license'||kind==='database'){
  const parent=list.find(x=>x.Id!==s.id&&x[kind==='license'?'licenses':'databases'].some(d=>d.Key===value));
  if(parent)label.append(link('Open '+parent.Label,'/servers/'+parent.Id+(kind==='license'?'#Licenses':'#Databases')));
 }
 if(key==='Host'&&value)label.append(link('Open host','/servers/'+value));
 return label;
}
function attachments(row,parent){
 if(!s.admin||!current)return;
 const line=group('actions');
 for(const a of s.files.filter(f=>f.row===row.Key))line.append(link(a.name,'/servers/file/'+a.id));
 if(edit){
  const input=el('input',null,'file');input.type='file';input.accept='.pdf,.jpg,.jpeg,.png,.lic,.key';input.setAttribute('aria-label','Attach file');
  line.append(input,btn('Upload file',async()=>{
   if(dirty||!input.files.length){warn('Save any changes first, then select a file.');return}
   try{await post('upload',{id:s.id,row:row.Key,file:input.files[0]});location.reload()}catch(e){warn(e.message)}
  },'secondary'));
 }
 parent.append(line);
}
function render(){
 nav.replaceChildren();pane.replaceChildren();
 const sections=Object.keys(s.fields).filter(x=>x!=='Replication'||overview.Type==='VM');
 if(overview.Type==='Physical'&&current)sections.splice(1,0,'Virtual machines');
 if(!sections.includes(tab))tab='Overview';
 if(tab==='Replication'&&!db[tab].length)db[tab].push(fresh());
 for(const k of sections){
  const b=btn(k,()=>{tab=k;history.replaceState(null,'','#'+encodeURIComponent(k));render()},tab===k?'picked':'');
  if(db[k]?.length&&!s.single.includes(k))b.append(el('span',db[k].length));
  nav.append(b);
 }
 const sheet=el('section',null,'sheet');pane.append(sheet);
 const head=group('spread',el('h2',tab));sheet.append(head);
 if(tab==='Virtual machines'){
  for(const title of ['Hosted VMs','Replica VMs']){
   const matches=list.filter(x=>!x.Archived&&x.type==='VM'&&(title==='Hosted VMs'?x.host===String(s.id):x.replica.includes(String(s.id))));
   sheet.append(el('p',title+' · '+matches.length),group('actions',...matches.map(serverLink)));
  }
  return;
 }
 const single=s.single.includes(tab);
 if(!single&&edit)head.append(btn('+ Add row',()=>{db[tab].push(fresh());dirty=true;render();pane.lastChild?.lastChild?.scrollIntoView({block:'nearest'})},'secondary'));
 if(tab==='Shared licenses')sheet.append(el('p','Reference a license saved on another server. Its key and dates stay on the original record.','muted'));
 if(tab==='Bindings')sheet.append(el('p','Record the protocol, IP address, port and hostname used to reach an IIS site. For HTTPS, add the certificate expiry for a reminder. Saving here does not change IIS.','muted'));
 if(tab==='Accounts')sheet.append(el('p','Choose a saved application, site, instance or database. Leave Assigned to on Server for a system account.','muted'));
 if(tab==='Replication')sheet.append(el('p','Primary host: '+(list.find(x=>String(x.Id)===overview.Host)?.Label||'Not assigned'),'muted'));
 if(tab==='Maintenance'){
  const latest=db[tab].map(r=>r.Values['Maintenance date']||'').sort().pop();
  sheet.append(el('p',db[tab].length+' visits · Last service: '+(latest?latest.split('-').reverse().join('/'):'—')+' · Total recorded cost: '+db[tab].reduce((n,row)=>n+(Number(row.Values['Cost'])||0),0).toFixed(3)+'','muted'));
 }
 if(!db[tab].length)sheet.append(el('div','No entries yet.','empty'));
 for(const row of db[tab]){
  const box=el('div',null,single?'':'record'),fields=group('fields');
  if(!single){
   const h=group('spread',el('h3',labelOf(tab,row)));
   if(edit)h.append(btn('Remove',()=>{if(confirm('Remove this row and its saved values on save?')){db[tab].splice(db[tab].indexOf(row),1);dirty=true;render()}},'link danger'));
   box.append(h);
  }
  for(const spec of s.fields[tab].split('|')){const node=field(row,spec);if(node)fields.append(node)}
  box.append(fields);sheet.append(box);
  if(['Maintenance','Licenses','Overview'].includes(tab))attachments(row,box);
 }
}
try{tab=decodeURIComponent(location.hash.slice(1))||tab}catch{}
render();
})();
