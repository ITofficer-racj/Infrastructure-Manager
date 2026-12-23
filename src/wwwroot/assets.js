(()=>{
const root=document.getElementById('assets'),s=JSON.parse(root.dataset.info),k=s.kind,db=s.body,list=s.records;
const current=list.find(x=>x.Id===s.id),edit=s.admin&&!current?.Archived;
const base='/assets/'+k,href=x=>'/assets/'+x.Kind+'/'+x.Id;
const get=id=>list.find(x=>String(x.Id)===String(id));
const asList=v=>(v||'').split(',').filter(Boolean);
const labels={docs:'document',computers:'computer',departments:'department',pbx:'PBX',cloud:'cloud service',providers:'provider account',hosting:'hosting plan',domains:'domain',dns:'DNS zone',certs:'SSL certificate',websites:'website',printers:'printer',firewalls:'firewall',routers:'router',vlans:'VLAN',ups:'UPS',racks:'cabinet',switches:'switch',mail:'email account',plans:'subscription',licenses:'software license',recorders:'recorder',cameras:'camera',internet:'line',vpn:'VPN account',nas:'NAS',controllers:'controller',sites:'site',ssids:'SSID',aps:'access point',credentials:'credential',fingerprint:'device'};
const columns={docs:['Category','Status','Revision','Owner','Last reviewed','Tags'],computers:['Department','Employee name','Brand','IP address','Status'],departments:['Status'],pbx:['Brand','Model','IP address','Location'],cloud:['Service type','Provider','Provider account','Expiry date'],providers:['Provider','Expiry date'],hosting:['Hosting type','Provider','Server IP','Expiry date'],domains:['Provider','Hosting','Expiry date'],dns:['Domain','Provider','Expiry date'],certs:['Domain','Provider','Certificate type','Expiry date'],websites:['Domain','Hosting','Provider','Expiry date'],printers:['Connection','IP address','Ink / Toner','Department','Employee name'],firewalls:['Management IP','Model','Firmware version','Location','Support expiry'],routers:['Operation mode','Network connection','Internet line','Firewall','Firewall interface'],vlans:['VLAN ID','Network address','Gateway','DHCP','Firewall'],ups:['Location','Capacity','Unit','Battery count','Next battery replacement'],racks:['Cabinet number','Building','Location','Rack size (U)','Used U','Available U'],switches:['IP address','Brand','Model','Location','Total ports','PoE support'],mail:['Employees','Mobile access','Status','Subscription','Expiry date'],plans:['Provider','Seats','Linked accounts','Expiry date','Renewal date'],licenses:['Purchase type','Version','Seats','Expiry date','Renewal date'],recorders:['Device number','Device type','IP address','Location','Total channels','Used','Available'],cameras:['IP address','Brand','Location'],internet:['Account manager','Manager mobile','Manager email'],vpn:[],nas:['IP address','Model','Total capacity (TB)','Location'],controllers:['Controller IP','Host server'],sites:['Controller'],ssids:['Site','Access permission'],aps:['Site','AP type','IP address','Location'],credentials:['Site','Username'],fingerprint:['IP address','Location','Name at UNIS','UNIS server']};
const related=x=>list.filter(y=>!y.Archived&&(
 x.Kind==='sites'&&y.values.Site===String(x.Id)||
 x.Kind==='controllers'&&y.Kind==='sites'&&y.values.Controller===String(x.Id)||
 y.Kind==='aps'&&['ssids','credentials'].includes(x.Kind)&&asList(y.values[x.Kind==='credentials'?'Admin accounts':'SSIDs']).includes(String(x.Id))));
const apSummary=rows=>{
 const aps=rows.filter(x=>x.Kind==='aps'&&!x.Archived);
 return aps.length+' APs · '+aps.filter(x=>x.values['AP type']==='Indoor').length+' indoor · '+aps.filter(x=>x.values['AP type']==='Outdoor').length+' outdoor';
};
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
 const r=await fetch(base+'/'+path,{method:'POST',body:form});
 if(r.redirected||!r.ok){throw new Error(r.redirected?'Session expired. Sign in again.':r.status===400?(await r.text()).slice(0,180)||'Check the values.':r.status===409?'Record changed. Reload to continue.':'Unable to complete this request. Check access and session.')}
 return r;
}
const rights=['Live','Playback','Export','PTZ'],usersTab='Users & permissions';
const cctv=['recorders','cameras'].includes(k);
const channelName=n=>n?'CH'+String(n).padStart(2,'0'):'Unnumbered';
const activeCams=()=>list.filter(x=>x.Kind==='cameras'&&!x.Archived);
const tableFor=(titles)=>{
 const table=el('table',null,'cctable'),tr=el('tr');for(const title of titles)tr.append(el('th',title));table.append(tr);return table;
};
function cells(table,...values){
 const r=el('tr');for(const value of values){const cell=el('td');cell.append(value||'—');r.append(cell)}
 table.append(r);return r;
}
function scope(text,channels){
 if(text==='*')return 'All';
 const ids=asList(text),nums=channels.filter(c=>ids.includes(c.Key)).map(c=>c.n?Number(c.n):0).sort((a,b)=>a-b);
 const chunks=[];
 for(let i=0;i<nums.length;i++){
  if(!nums[i]){chunks.push('?');continue}
  const start=nums[i];while(i+1<nums.length&&nums[i+1]===nums[i]+1)i++;
  chunks.push(start===nums[i]?String(start):start+'–'+nums[i]);
 }
 return chunks.join(', ')||'None';
}
function userOverview(){
 const search=el('input');search.type='search';search.placeholder='Employee, login or recorder';search.setAttribute('aria-label','Search CCTV users');
 const box=el('section',null,'scroll');
 root.append(group('spread',el('h1','CCTV Users Overview'),search),box);
 function update(){
  const table=tableFor(['Recorder','Employee','Username','Access',...rights]);
  for(const rec of list.filter(x=>x.Kind==='recorders'&&!x.Archived))for(const u of rec.users){
   if(![rec.Label,rec.values['IP address'],u.login,u.employee,u.department,u.role].join(' ').toLowerCase().includes(search.value.trim().toLowerCase()))continue;
   const access=u.access==='Full'?'Full':u.grants[0]==='*'&&!u.grants.slice(1).some(Boolean)?'Live only':u.grants.some(Boolean)?'Custom':'None';
   cells(table,link(rec.Label,href(rec)+'#'+encodeURIComponent(usersTab)),u.employee,u.login,access,...u.grants.map(x=>scope(u.access==='Full'?'*':x,rec.channels)));
  }
  box.replaceChildren(table);if(table.rows.length===1)box.append(el('div','No matching users.','empty'));
 }
 search.oninput=update;update();
}
if(cctv){
 const overviewPage=!s.id&&new URLSearchParams(location.search).has('users');
 const strip=group('pills wireless',link('NVR / DVR','/assets/recorders'),link('Camera Inventory','/assets/cameras'),link('Users Overview','/assets/recorders?users=1'));
 strip.children[overviewPage?2:k==='recorders'?0:1].classList.add('picked');
 root.append(el('small','CCTV MANAGEMENT'),strip);
 if(overviewPage){userOverview();return}
}

const wireless=s.wireless.includes(k);
const cloudSection=s.cloudKinds.includes(k);
if(cloudSection){
 const strip=group('pills wireless');
 for(const kind of s.cloudKinds){
  const a=link(s.titles[kind],'/assets/'+kind);if(k===kind)a.classList.add('picked');strip.append(a);
 }
 root.append(strip);
}
const network=['firewalls','routers','vlans','switches'];
if(network.includes(k)){
 const strip=group('pills');
 for(const kind of network){
  const a=link(s.titles[kind],'/assets/'+kind);if(k===kind)a.classList.add('picked');strip.append(a);
 }
 root.append(strip);
}
const power=['ups','racks'];
if(power.includes(k)){
 const strip=group('pills');
 for(const kind of power){
  const a=link(s.titles[kind],'/assets/'+kind);if(k===kind)a.classList.add('picked');strip.append(a);
 }
 root.append(strip);
}
const members=id=>list.filter(x=>x.Kind==='mail'&&!x.Archived&&x.values.Subscription===String(id));
if(['mail','plans'].includes(k)){
 const strip=group('pills');
 for(const kind of ['mail','plans']){
  const a=link(s.titles[kind],'/assets/'+kind);if(k===kind)a.classList.add('picked');strip.append(a);
 }
 root.append(strip);
}
if(!cctv)root.append(el('small',wireless?'WIRELESS MANAGEMENT':'INFRASTRUCTURE'));
if(wireless){
 const strip=group('pills wireless');
 for(const slug of s.wireless)strip.append(link(s.titles[slug],'/assets/'+slug));
 strip.children[s.wireless.indexOf(k)].classList.add('picked');root.append(strip);
}
const value=(x,field)=>{
 if(cloudSection){
  if(field==='Provider')return x.values.Provider||get(x.values['Provider account'])?.values.Provider||'';
  if(['Provider account','Domain','Hosting','SSL certificate'].includes(field))return get(x.values[field])?.Label||'';
 }
 if(network.includes(k)&&['Internet line','Firewall'].includes(field))return get(x.values[field])?.Label||'';
 if(field==='Firewall interface')return get(x.values.Firewall)?.ports.find(r=>r.Key===x.values[field])?.name||'';
 if(x.Kind==='racks'&&['Used U','Available U'].includes(field)){
  const used=x.usedUnits;
  return field==='Used U'?String(used):remaining(x.values['Rack size (U)'],used);
 }
 if(x.Kind==='mail'){
  if(field==='Department')return x.values.Department||[...new Set(x.departments.filter(Boolean))].join(', ');
  if(field==='Employees')return x.employees.filter(Boolean).join(', ');
  const plan=get(x.values.Subscription);
  if(field==='Subscription')return plan?plan.Label+(plan.Archived?' (archived)':''):'';
  if(field==='Expiry date')return plan?.values[field]||'';
 }
 if(field==='Linked accounts')return String(members(x.Id).length);
 if(k==='recorders'&&field==='Used')return String(x.channels.length);
 if(k==='recorders'&&field==='Available')return remaining(x.values['Total channels'],x.channels.length);
 const v=x.values[field];if(!v)return '';
 if(['Site','Controller'].includes(field))return get(v)?.Label||'Unavailable';
 if(['Host server','UNIS server'].includes(field))return s.servers.find(y=>String(y.Id)===v)?.Label||'Unavailable';
 return v;
};
function printerBatch(data,existing){
 const allowed=['Printer model','Department','Employee name','Connection','IP address','Ink / Toner','Location','Notes','Serial number'];
 const norm=v=>(v||'').trim().toLowerCase();
 const identity=v=>JSON.stringify(['Printer model','Department','Employee name','Location'].map(key=>norm(v[key])));
 const pending=[],skipped=[];
 if(data?.format!=='IMGR-PRINTERS-1'||!Array.isArray(data.printers)||!data.printers.length||data.printers.length>500)throw Error('Invalid printer inventory.');
 const seen=existing.filter(x=>x.Kind==='printers').map(x=>x.values);
 for(const [i,v] of data.printers.entries()){
  const invalid=()=>{throw Error('Check printer row '+(i+1)+'. No records saved.')};
  if(!v||typeof v!=='object'||Object.entries(v).some(([key,val])=>!allowed.includes(key)||typeof val!=='string'||val.length>512||val!==val.trim()))invalid();
  const ip=v['IP address'],serial=norm(v['Serial number']);
  if(!v['Printer model']||!['USB','IP'].includes(v.Connection))invalid();
  if(v.Connection==='USB'?ip:!ip||ip.split('.').length!==4||ip.split('.').some(n=>!/^(0|[1-9][0-9]{0,2})$/.test(n)||Number(n)>255))invalid();
  const duplicate=seen.some(x=>(ip&&ip===norm(x['IP address']))||(serial&&serial===norm(x['Serial number']))||
   (v.Connection==='USB'&&x.Connection==='USB'&&identity(v)===identity(x)&&(!serial||!norm(x['Serial number']))));
  if(duplicate)skipped.push(i+1);
  else{pending.push(v);seen.push(v)}
 }
 return {pending,skipped};
}
function cameraDetails(actions){
 const file=el('input'),panel=el('section',null,'sheet'),open=btn('Update camera details',()=>file.click(),'secondary');
 file.type='file';file.accept='.json';file.hidden=panel.hidden=true;
 actions.append(open,file);root.append(panel);
 const close=()=>{panel.hidden=true;panel.replaceChildren();open.disabled=false};
 const cancel=btn('Cancel',close,'link');
 file.onchange=async()=>{
  const src=file.files[0];file.value='';if(!src||busy)return;
  open.disabled=true;panel.hidden=false;panel.replaceChildren(el('p','Comparing camera details…'));
  try{
   if(src.size>1500000)throw Error();
   const devices=JSON.parse(await src.text()),allowed=['ip','mac','model','serial','firmware'];
   if(!Array.isArray(devices)||!devices.length||devices.some(d=>Object.keys(d).length!==5||allowed.some(k=>typeof d[k]!=='string')))throw Error();
   async function send(selected){
    const r=await fetch(base+'/details',{method:'POST',redirect:'error',headers:{'Content-Type':'application/json','RequestVerificationToken':token},body:JSON.stringify({devices,selected})});
    if(!r.ok)throw Error();
    return r.json();
   }
   const {preview}=await send(null);
   const table=tableFor(['Update','IP address','Match','Channel links','Model','MAC address','Serial number','Firmware','Missing fields / skip reason']);
   const checks=[],select=el('input'),selectLabel=el('label'),summary=el('strong');
   select.type='checkbox';selectLabel.append(select,' Select all eligible');
   const chosen=()=>checks.filter(c=>c.checked).map(c=>c.value);
   const apply=btn('Save selected',async()=>{
    const tickets=chosen();
    if(busy||!tickets.length||!confirm('Fill missing details on '+tickets.length+' cameras? Verify IP-only matches before saving.'))return;
    busy=true;root.inert=true;summary.textContent='Saving…';
    try{
     const result=await send(tickets);
     if(!result.saved||result.count!==tickets.length)throw Error();
     imgrSave.move(base);
    }catch{panel.replaceChildren(el('p','Save not confirmed. Refresh and compare again before retrying.'),cancel)}
    finally{busy=false;root.inert=false}
   });
   function update(){
    const count=chosen().length;
    summary.textContent=count+' selected · '+checks.length+' eligible · '+(devices.length-checks.length)+' skipped';
    apply.disabled=!count;select.disabled=!checks.length;
    select.checked=!!count&&count===checks.length;select.indeterminate=count>0&&!select.checked;
   }
   select.onchange=()=>{for(const c of checks)c.checked=select.checked;update()};
   preview.forEach((x,i)=>{
    const d=devices[i],check=el('input');check.type='checkbox';check.disabled=!x.ticket;
    check.value=x.ticket;check.setAttribute('aria-label','Update '+d.ip);check.onchange=update;
    if(x.ticket)checks.push(check);
    cells(table,check,d.ip,x.basis,String(x.links),d.model,d.mac,d.serial,d.firmware,x.status||x.fields.join(', '));
   });
   update();
   panel.replaceChildren(el('h2','Update existing cameras'),el('p','Verify IP-only matches, especially if addresses have changed. Only empty fields will be filled. Passwords, IP addresses and channel links stay unchanged.'),
    group('spread',summary,group('actions',selectLabel,cancel,apply)),group('scroll cameraReview',table));
  }catch{panel.replaceChildren(el('p','Comparison failed. Check your session and use the camera update JSON file.'),cancel)}
 };
}
function cctvImport(actions){
 const mail=k==='mail',plan=el('select');
 if(mail){
  plan.add(new Option('No subscription',''));
  for(const a of list.filter(x=>x.Kind==='plans'&&!x.Archived))plan.add(new Option(a.Label,a.Id));
 }
 const rec=k==='recorders',label=mail?'email accounts':rec?'recorders':'cameras';
 const file=el('input');file.type='file';file.accept='.xlsx';file.hidden=true;
 const review=el('section',null,'sheet'),open=btn('Import Excel',()=>file.click(),'secondary');
 review.hidden=true;
 actions.append(file,open);root.append(review);
 function show(...nodes){review.hidden=false;review.replaceChildren(...nodes)}
 function close(){review.hidden=true;review.replaceChildren();open.disabled=false}
 file.onchange=async()=>{
  const source=file.files[0];file.value='';
  if(!source||busy)return;
  open.disabled=true;
  const cancel=btn('Cancel',close,'link');
  if(!/\.xlsx$/i.test(source.name)||source.size>2097152){
   show(el('p','Select the .xlsx template (up to 2 MB).'),cancel);return;
  }
  show(el('p','Checking Excel rows…'));
  try{
   const bytes=await source.arrayBuffer();
   async function send(save,selection=''){
    const response=await fetch(base+'/import?save='+save+(mail?'&plan='+encodeURIComponent(plan.value):''),{method:'POST',redirect:'error',headers:{
     'Content-Type':'application/octet-stream','RequestVerificationToken':token,'X-Camera-Rows':selection
    },body:bytes});
    const result=await response.json().catch(()=>null);
    if(!response.ok||!result)throw Error(result?.error||'Refresh and check the inventory before retrying.');
    return result;
   }
   const preview=await send(false),count=preview.rows.filter(x=>!x.skip).length;
   const table=tableFor(mail?['Excel row','Email address','Department','Employees','Mobile','Status','Password supplied','Action']:['Excel row','IP address','MAC address',...(rec?['Model','Online key supplied']:[]),'Password supplied','Action']);
   for(const x of preview.rows)cells(table,String(x.row),x.ip,x.mac,...(mail?[x.employee,x.mobile,x.status]:[]),...(rec?[x.model,x.hasKey?'Yes':'No']:[]),x.hasPassword?'Yes':'No',x.skip?'Skip · '+x.skip:'Add');
   const save=btn('Save '+count+' '+label,async()=>{
    if(busy||!count)return;
    busy=true;root.inert=true;show(el('p','Saving '+label+'…'));
    try{
     const result=await send(true,preview.selection);
     if(!result.saved||result.count!==count)throw Error('Save not confirmed. Refresh the page.');
     imgrSave.move(base);
    }catch(e){show(el('p','Save not confirmed. Refresh and check the inventory before retrying.'),cancel)}
    finally{busy=false;root.inert=false}
   });
   save.disabled=!count;
   show(group('spread',el('h2',mail?'Microsoft 365 import':rec?'NVR / DVR import':'Camera import'),group('actions',cancel,save)),
    el('p',count+' new '+label+' · '+(preview.rows.length-count)+' skipped. Existing and archived records stay unchanged.'),
    ...(mail?[group('actions',el('span','Subscription for all new accounts'),plan)]:[]),
    group('scroll',table));
  }catch(e){show(el('p',e.message),cancel)}
 };
}
function printerImport(actions){
 const file=el('input');file.type='file';file.accept='.json';file.hidden=true;
 const load=btn('Import printers',()=>file.click(),'secondary');
 actions.append(file,load);
 const status=el('p');status.setAttribute('role','status');root.append(status);
 file.onchange=async()=>{
  const src=file.files[0];file.value='';if(!src||busy)return;
  let saved=0,started=false;busy=true;load.disabled=true;
  try{
   if(src.size>1500000)throw Error('File too large.');
   const data=JSON.parse(await src.text());
   const response=await fetch(base,{cache:'no-store'});
   if(!response.ok||response.redirected)throw Error('Reload and sign in again.');
   const live=new DOMParser().parseFromString(await response.text(),'text/html').querySelector('#assets');
   const {pending,skipped}=printerBatch(data,JSON.parse(live.dataset.info).records);
   const skip=skipped.length?' Skipped possible duplicates (including archived), rows: '+skipped.join(', '):'';
   status.textContent=pending.length+' new printers.'+skip;
   if(!pending.length||!confirm('Save '+pending.length+' new printers ('+pending.filter(v=>v.Connection==='IP').length+' IP)? Existing records will not change.'+skip))return;
   started=true;root.inert=true;
   for(const Values of pending){
    status.textContent='Saving '+(saved+1)+' of '+pending.length;
    await imgrSave.record(base,{id:0,version:0},{Overview:[{Key:crypto.randomUUID().replaceAll('-',''),Values}],Maintenance:[]},token);
    saved++;
   }
   imgrSave.move(base);
  }catch(e){
   status.textContent=started?saved+' confirmed. Refresh before retrying. '+e.message:'Nothing saved. '+e.message;
   imgrSave.error(Error(status.textContent));
  }finally{busy=false;root.inert=false;load.disabled=false}
 };
}
if(!s.id){
 const actions=group('actions');
 if(k==='computers')actions.append(link('Annual PM','/computers/plan'),link('Review links','/computers/plan?review=true'),link('Departments','/assets/departments'));
 if(s.admin&&k==='printers')printerImport(actions);
 if(s.admin&&(cctv||k==='mail'))cctvImport(actions);
 if(s.admin&&k==='cameras')cameraDetails(actions);
 if(s.admin)actions.append(link('Bulk delete','/manage?kind='+k));
 if(s.admin)actions.append(link('+ Add '+labels[k],base+'/-1'));
 root.append(group('spread',el('h1',s.titles[k]),actions));
 const tabs=group('pills'),search=el('input'),box=el('section',null,'scroll'),summary=el('div',null,'muted');
 search.type='search';search.placeholder='Search records';search.setAttribute('aria-label','Search records');
 root.append(group('spread',tabs,search),summary,box);
 const filters=[];
 if(k==='docs'){
  search.placeholder='Search title, category, owner or tags';
  const bar=group('actions');
  for(const key of ['Category','Status']){
   const select=el('select');select.setAttribute('aria-label',key);
   select.add(new Option('All · '+key,''));
   for(const v of [...new Set(list.map(x=>x.values[key]).filter(Boolean))].sort())select.add(new Option(v,v));
   select.onchange=renderList;bar.append(select);
   filters.push(x=>!select.value||x.values[key]===select.value);
  }
  root.insertBefore(bar,summary);
 }
 if(k==='mail'){
  const bar=group('actions');
  root.insertBefore(bar,summary);
  for(const key of ['Department','Employees','Mobile access','Status','Subscription']){
   const field=el('select'),options=list.filter(x=>x.Kind==='mail').flatMap(x=>key==='Employees'?x.employees:[value(x,key)]);
   field.setAttribute('aria-label',key);
   field.add(new Option('All · '+key,''));
   for(const v of [...new Set(options.filter(Boolean))].sort())field.add(new Option(v,v));
   field.onchange=renderList;bar.append(field);
   filters.push(x=>!field.value||(key==='Employees'?x.employees.includes(field.value):value(x,key)===field.value));
  }
 }
 let archived=false;
 function renderList(){
  tabs.replaceChildren();
  const entries=list.filter(x=>x.Kind===k);
  for(const flag of s.admin?[false,true]:[false])tabs.append(btn((flag?'Archived':'Active')+' · '+entries.filter(x=>x.Archived===flag).length,()=>{archived=flag;renderList()},flag===archived?'picked':''));
  const shown=entries.filter(x=>x.Archived===archived&&filters.every(f=>f(x))&&[x.Label,...x.departments,...x.employees,...Object.keys(x.values).map(key=>value(x,key))].join(' ').toLowerCase().includes(search.value.toLowerCase().trim()));
  const dept=x=>value(x,'Department')||'Unassigned';
  const totals=new Map();
  if(k==='mail'){
   shown.sort((a,b)=>dept(a).localeCompare(dept(b))||a.Label.localeCompare(b.Label));
   for(const x of shown)totals.set(dept(x),(totals.get(dept(x))||0)+1);
   summary.textContent=shown.length+' accounts · Microsoft 365';
  }
  let previous='';
  const table=el('table'),head=el('tr');
  for(const col of [k==='mail'?'Email address':k==='printers'?'Printer model':k==='vpn'?'Username':k==='internet'?'Provider · Reference · Building':'Name',...columns[k],...(['sites','credentials','ssids'].includes(k)?['Access points']:[])])head.append(el('th',col));
  if(s.admin)head.append(el("th","Actions"));
  table.append(head);
  for(const x of shown){
   if(k==='mail'&&previous!==dept(x)){
    previous=dept(x);
    const section=el('tr'),heading=el('th',previous+' · '+totals.get(previous));
    heading.colSpan=head.children.length;section.append(heading);table.append(section);
   }
   const row=el('tr'),name=el('td');name.append(link(x.Label,href(x)));row.append(name);
   for(const col of columns[k])row.append(el('td',value(x,col)||'—'));
   if(['sites','credentials','ssids'].includes(k))row.append(el('td',apSummary(related(x))));
   if(s.admin){const cell=el('td');if(k!=='computers'||x.values.Status!=='Archived')cell.append(link(x.Archived?'Manage':'Delete',(x.Archived?'/recycle':'/manage')+'?pick=asset-'+x.Id));row.append(cell)}
   table.append(row);
  }
  if(k==='aps')summary.textContent=archived?'':apSummary(shown);
  box.replaceChildren(table);
  if(!shown.length)box.append(el('div',entries.length?'No matching records.':'No records yet.','empty'));
 }
 search.oninput=renderList;renderList();return;
}
const stored=new Set(Object.values(db).flat().flatMap(r=>Object.keys(r.Values).filter(k=>r.Values[k]==='stored').map(k=>r.Key+k)));
const fresh=()=>({Key:crypto.randomUUID().replaceAll('-',''),Values:{}});
for(const name of Object.keys(s.fields)){
 db[name]??=[];
 if(name==='Overview'&&!db[name].length)db[name].push(fresh());
}
let tab='Overview';
const top=group('actions'),nav=el('section',null,'subtabs'),pane=el('div'),overview=db.Overview[0].Values;
if(['plans','mail'].includes(k)&&!overview.Provider)overview.Provider='Microsoft 365';
const linked=current?related(current):[];
if(s.id<0&&['computers','departments'].includes(k))overview.Status='Active';
if(k==='computers'&&s.id<0)for(const n of ['Hardware','Software','Network & Security','Email & Printers'])if(!db[n].length)db[n].push(fresh());
if(k==='docs'&&s.id<0)overview.Status='Draft';
let reading=k==='docs'&&s.id>0;
const sections=Object.keys(s.fields).filter(n=>n!=='Source history'||(s.admin&&db[n].length));
if(k==='docs'&&edit){
 const toggle=btn(reading?'Edit':'Preview',()=>{reading=!reading;toggle.textContent=reading?'Edit':'Preview';tab='Overview';render()},'secondary');
 top.append(toggle);
}
if(edit)top.append(btn('Save',save),el('span','Saves all tabs','muted'));
if(s.admin&&current&&!(k==='computers'&&overview.Status==='Archived'))top.append(link(current.Archived?'Restore / Delete permanently':'Delete',(current.Archived?'/recycle':'/manage')+'?pick=asset-'+s.id));
root.append(link('← '+s.titles[k],base),group('spread',el('h1',current?.Label||'New '+labels[k]),top),msg,sections.length>1?group('servergrid',nav,pane):pane);
addEventListener('beforeunload',e=>{if(dirty){e.preventDefault();e.returnValue=''}});
async function save(){
 if(busy)return;
 for(const input of pane.querySelectorAll('input[type=time]'))if(input.value)input.nextElementSibling.click();
 if(k==='credentials'&&linked.length&&overview.Password!=='stored'&&overview.Password!==undefined&&!confirm('Update the shared password for '+linked.map(a=>a.Label).join(', ')+'?'))return;
 busy=true;msg.textContent='';imgrSave.busy(root,true);
 try{
  const body=structuredClone(db);
  const clearIP=k==='printers'&&overview.Connection!=='IP';
  if(clearIP)delete body.Overview[0].Values['IP address'];
  for(const [name,rows] of Object.entries(body))for(const row of rows)for(const spec of s.fields[name].split('|')){
   const [field,t]=spec.split(':');if(t==='secret'&&row.Values[field]==='stored')row.Values[field]='keep';
  }
  const result=await imgrSave.record(base,s,body,token);
  dirty=false;
  if(s.id<=0){
   imgrSave.move(base+'/'+result.id+'#'+encodeURIComponent(tab));
   return;
  }
  // A hash change alone does not load a new document. Advance the version here.
  imgrSave.accept(s,db,body,stored,result);
  if(clearIP)delete overview['IP address'];
  const label=labelOf('Overview',db.Overview[0]);
  root.querySelector('h1').textContent=label;
  const y=window.scrollY;
  render();window.scrollTo(0,y);imgrSave.ok();
 }catch(e){imgrSave.error(e)}finally{busy=false;imgrSave.busy(root,false)}
}
function labelOf(section,r){return r.Values[s.fields[section].split('|')[0].split(':')[0]]||section+' #'+(db[section].indexOf(r)+1)}
const server=()=>s.servers.find(x=>String(x.Id)===(overview['Host server']||overview['UNIS server']));
function options(t){
 if(t==='fwport')return (get(overview.Firewall)?.ports||[]).map((r,i)=>[r.Key,r.name||'Interface '+(i+1)]);
 if(t==='endpoint')return devices.map(d=>[d.key,d.name]);
 if(t==='server')return s.servers.map(x=>[x.Id,x.Label+(x.Archived?' (archived)':'')]);
 if(t==='application')return (server()?.apps||[]).map(x=>[x.Key,x.name||'Unnamed application']);
 if(t==='account')return (server()?.accounts||[]).filter(x=>!overview['Server application']||x.app===overview['Server application']).map(x=>[x.Key,x.name||'Unnamed account']);
 if(t.startsWith('@'))return db[t.slice(1)].map(x=>[x.Key,labelOf(t.slice(1),x)]);
 if(t==='services')return ['Exchange','OneDrive','SharePoint','Teams'].map(v=>[v,v]);
 if(t==='days')return ['Mon','Tue','Wed','Thu','Fri','Sat','Sun'].map(v=>[v,v]);
 if(Object.hasOwn(s.titles,t.replace('*','')))return list.filter(x=>x.Kind===t.replace('*','')).map(x=>[String(x.Id),x.Label+(x.Archived?' (archived)':'')]);
 if(t.includes(','))return t.split(',').map(v=>[v,v]);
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
function computerLinks(v,key,type){
 const mail=type==='mail',license=type==='licenses',chosen=new Set(asList(v[key]));
 const panel=group(''),count=el('b'),linked=group(''),results=group(''),search=el('input');
 const catalog=list.filter(x=>x.Kind===type).map(x=>{
  const a=x.values;
  const meta=license?[a.Version,a.Vendor,a['Purchase type'],a['Expiry date'],'#'+x.Id]:mail?[a['Display name'],a.Department,...(x.departments||[]),...(x.employees||[])]:[a.Connection,a['IP address'],a.Department,a['Employee name'],a.Location];
  const detail=[...new Set(meta.filter(Boolean))].join(' · ');
  return {id:String(x.Id),x,detail,text:[x.Label,detail,x.Id].join(' ').toLowerCase()};
 });
 const lookup=new Map(catalog.map(r=>[r.id,r]));
 panel.style.minWidth='0';panel.style.alignSelf='start';
 panel.append(count,linked);
 search.type='search';search.autocomplete='off';
 search.placeholder=license?'Search software, version, vendor or record #':mail?'Search email, employee or department':'Search model, IP, employee or department';
 search.setAttribute('aria-label','Search '+key);
 results.style.maxHeight='235px';results.style.overflowY='auto';
 if(edit)panel.append(search,results);
 function entry(id,selected){
  const item=lookup.get(id),x=item?.x;
  const name=el('strong',x?x.Label+(x.Archived?' (archived)':''):'Unavailable #'+id);
  const info=group('',name),actions=group('line');
  info.style.overflowWrap='anywhere';info.style.minWidth='0';info.style.flex='1';
  if(item)info.append(el('div',item.detail||'#'+id,'muted'));
  if(selected&&x)actions.append(link('Open',href(x)));
  if(edit){
   const action=btn(selected?'Unlink':'Link',()=>{
    if(selected)chosen.delete(id);else chosen.add(id);
    v[key]=[...chosen].join(',');dirty=true;search.value='';draw();search.focus();
   },selected?'link danger':'secondary');
   action.setAttribute('aria-label',action.textContent+' '+name.textContent);
   actions.append(action);
  }
  const block=group('spread',info,actions);
  block.style.padding='9px 0';block.style.borderBottom='1px solid var(--line)';
  return block;
 }
 function filter(){
  results.replaceChildren();
  const q=search.value.trim().toLowerCase();
  if(!q)return;
  const matches=catalog.filter(r=>!r.x.Archived&&!chosen.has(r.id)&&q.split(/\s+/).every(w=>r.text.includes(w)));
  if(!matches.length)results.append(el('p','No other matches','muted'));
  for(const r of matches)results.append(entry(r.id,false));
  results.scrollTop=0;
 }
 function draw(){
  count.textContent=key+' · '+chosen.size;
  linked.replaceChildren();
  if(!chosen.size)linked.append(el('p',license?'No license linked':mail?'No email linked':'No printer linked','muted'));
  for(const id of chosen)linked.append(entry(id,true));
  filter();
 }
 search.oninput=filter;
 search.onkeydown=e=>{if(e.key==='Escape'){search.value='';filter()}};
 draw();return panel;
}
function docDevice(v,key){
 const wrap=group('wide'),query=el('input'),results=group(''),chosen=group('line');
 query.type='search';query.placeholder='Find a device by name or IP';
 function draw(){
  chosen.replaceChildren();
  const d=devices.find(x=>x.key===v[key]);
  if(d)chosen.append(link(d.name,d.url));
  if(edit){
   if(d)chosen.append(btn('Unlink',()=>{delete v[key];dirty=true;draw();query.focus()},'link danger'));
   query.hidden=!!d;
  }
 }
 query.oninput=()=>{
  results.replaceChildren();
  const q=query.value.trim().toLowerCase();if(!q)return;
  const found=devices.filter(d=>!d.archived&&d.name.toLowerCase().includes(q));
  for(const d of found.slice(0,12))results.append(group('line',btn(d.name,()=>{v[key]=d.key;query.value='';results.replaceChildren();dirty=true;draw()},'secondary')));
  if(!found.length||found.length>12)results.append(el('p',found.length?'Showing 12 matches. Refine your search.':'No matches','muted'));
 };
 wrap.append(el('b','Device'),chosen);if(edit)wrap.append(query,results);draw();return wrap;
}
function field(row,spec){
 const [key,t='']=spec.split(':'),v=row.Values,raw=v[key]||'';
 if(k==='docs'&&t==='endpoint')return docDevice(v,key);
 if(t==='adminlogin'&&!s.admin)return null;
 if(k==='printers'&&key==='IP address'&&v.Connection!=='IP')return null;
 if(k==='routers'&&['Firewall','Firewall interface'].includes(key)&&v['Network connection']?.startsWith('Standalone'))return null;
 if(t==='fwport'&&!v.Firewall)return null;
 if(key==='Warranty expiry'&&v['Under warranty']!=='yes')return null;
 if(k==='controllers'&&v['Server account']&&(key==='Username'||key==='Password')&&!raw)return null;
 if(k==='licenses'&&overview['Purchase type']==='One-time'&&['Expiry date','Renewal date'].includes(key)&&!raw)return null;
 if(t==='secret')return edit?secret(row,key):null;
 if(k==='computers'&&((tab==='Email & Printers'&&['*mail','*printers'].includes(t))||(tab==='Software'&&t==='*licenses')))return computerLinks(v,key,t.slice(1));
 let opts=options(t);
 if(key==='Department'&&s.departmentNames.length)opts=[...new Set([...s.departmentNames,...(raw?[raw]:[])])].map(x=>[x,x]);
 if(k==='computers'&&tab==='Overview'&&key==='Status'&&edit)opts=opts.filter(([v])=>v!=='Archived');
 const multi=t.startsWith('*')||['days','services'].includes(t);
 if(multi){
  const wrap=el('div',null,'wide');wrap.append(el('b',key));const line=group('line');wrap.append(line);
  const chosen=asList(raw);
  for(const [id,title] of opts){
   if(t.startsWith('*')&&overview.Site&&get(id)?.values.Site&&get(id).values.Site!==overview.Site&&!chosen.includes(id))continue;
   const inp=el('input');inp.type='checkbox';inp.checked=chosen.includes(id);inp.disabled=!edit;
   if(k==='computers'&&get(id)?.Archived&&!chosen.includes(id))continue;
   const extra=t==='*printers'?[get(id)?.values['IP address'],get(id)?.values['Employee name'],get(id)?.values.Department].filter(Boolean):[];
   const l=el('label');l.append(inp,' '+[title,...extra].join(' · '));
   inp.onchange=()=>{const values=new Set(asList(v[key]));if(inp.checked)values.add(id);else values.delete(id);v[key]=[...values].join(',');dirty=true};
   line.append(l);if(t.startsWith('*'))line.append(link('Open',href(get(id))));
  }
  if(!line.children.length)line.append(el('span','No matching records yet.','muted'));
  return wrap;
 }
 if(t==='times'){
  const wrap=el('div',null,'wide'),line=group('line');wrap.append(el('b','Backup times'),line);
  function refresh(){
   line.replaceChildren();
   for(const time of asList(v[key])){
    const [h,m]=time.split(':'),text=(+h%12||12)+':'+m+(+h<12?' AM':' PM');
    line.append(edit?btn(text+' ×',()=>{v[key]=asList(v[key]).filter(x=>x!==time).join(',');dirty=true;refresh()},'secondary'):el('span',text));
   }
   if(edit){
    const input=el('input');input.type='time';input.setAttribute('aria-label','Backup time');
    line.append(input,btn('Add time',()=>{if(!input.value)return;v[key]=[...new Set([...asList(v[key]),input.value])].sort().join(',');dirty=true;refresh()},'link'));
   }
  }refresh();return wrap;
 }
 const label=el('label',k==='computers'&&key==='Printer IP'?'Printer IP / USB port':key),inp=el(opts?'select':t==='long'?'textarea':'input');
 if(opts){
  inp.add(new Option('—',''));for(const [id,title] of opts)inp.add(new Option(title,id));
  if(raw&&!opts.some(([id])=>String(id)===raw))inp.add(new Option('Unavailable link',raw));
 }else if(t==='date')inp.type='date';
 else if(t==='count'||t==='capacity'){inp.type='number';inp.min=t==='count'?'1':'0.001';inp.step=t==='count'?'1':'any'}
 else if(t==='long'){label.className='wide';if(k==='docs')inp.rows=key==='Instructions'?14:4;if(key==='Email accounts')inp.placeholder='One email address per line'}
 if(t==='check'){inp.type='checkbox';inp.checked=raw==='yes';label.prepend(inp)}
 else{inp.value=raw;label.append(inp)}
 inp.disabled=!edit;
 inp.oninput=()=>{
  const prior=v[key]||'';
  v[key]=t==='check'?(inp.checked?'yes':''):inp.value;dirty=true;
  if(cloudSection&&s.cloudKinds.includes(t))render();
  if(k==='printers'&&key==='Connection')render();
  if(k==='routers'&&key==='Network connection'){
   if(inp.value.startsWith('Standalone')&&v.Firewall){
    if(!confirm('Remove the firewall link on save?')){inp.value=v[key]=prior;return}
    delete v.Firewall;delete v['Firewall interface'];
   }
   render();
  }
  if(k==='routers'&&key==='Firewall'){delete v['Firewall interface'];render()}
  if(key==='Total channels')sheetStats();
  if(key==='Purchase type'||t==='plans'||t==='endpoint'&&power.includes(k))render();
  if(t==='server')delete v['Server application'];
  if(k==='controllers'&&(t==='server'||t==='application'))delete v['Server account'];
  if(['server','application','account','sites','controllers','check'].includes(t))render();
 };
 if(raw&&['server','application','account'].includes(t)&&server())label.append(link('Open server','/servers/'+server().Id+(t==='account'?'#Accounts':t==='application'?'#Applications':'')));
 if(cloudSection&&key==='Provider'&&get(v['Provider account'])?.values.Provider)inp.placeholder=get(v['Provider account']).values.Provider;
 if(cloudSection&&key==='Provider'&&k==='domains')label.append(el('span','Registrar','muted'));
 if(raw&&[...s.cloudKinds,'sites','controllers','internet','firewalls'].includes(t)&&get(raw))label.append(link('Open '+labels[t],href(get(raw))));
 if(key==='Warranty expiry'&&!raw)label.append(el('div','Missing date','muted'));
 return label;
}
function attachments(row,parent){
 if(!s.admin||!current)return;
 const line=group('actions');
 for(const a of s.files.filter(f=>f.row===row.Key))line.append(link(a.name,base+'/file/'+a.id));
 if(edit){
  const input=el('input',null,'file');input.type='file';input.accept=k==='docs'?'.pdf,.docx,.jpg,.jpeg,.png':'.pdf,.jpg,.jpeg,.png';input.setAttribute('aria-label','Attach file');
  line.append(input,btn('Upload file',async()=>{
   if(dirty||!input.files.length){warn('Save any changes first, then select a file.');return}
   if(k==='docs'&&input.files[0].size>5242880){warn('Choose a file up to 5 MB.');return}
   const trigger=input.nextElementSibling;trigger.disabled=true;
   try{await post('upload',{id:s.id,row:row.Key,file:input.files[0]});if(!dirty)location.reload();else warn('File uploaded. Save your changes before refreshing.')}catch(e){warn(e.message)}finally{trigger.disabled=false}
  },'secondary'));
 }
 parent.append(line);
}
function remaining(total,used){return total?String(Math.max(0,Number(total)-used)):'—'}
function sheetStats(){
 pane.querySelector('.ccstats')?.replaceWith(summary());
 const output=pane.querySelector('#available');
 if(output)output.value=remaining(overview['Total channels'],db.Channels.length);
}
function summary(){
 const rows=db.Channels,ip=rows.filter(x=>x.Values.Connection==='Channel').length,pp=rows.filter(x=>x.Values.Connection==='Plug & Play').length;
 const capacity=overview['Total channels'];
 const stats=group('ccstats');
 for(const [name,count] of [['Total channels',capacity||'—'],['Used',rows.length],['Available',remaining(capacity,rows.length)],['Channel',ip],['Plug & Play',pp]]){
  const entry=el('div',name);entry.append(el('strong',String(count)));stats.append(entry);
 }
 if(ip+pp<rows.length)stats.append(el('div','Unclassified: '+(rows.length-ip-pp)));
 return stats;
}
function clearGrants(ch){
 for(const user of db[usersTab])for(const r of rights){
  const v=user.Values;
  if(v[r]&&v[r]!=='*')v[r]=asList(v[r]).filter(key=>key!==ch.Key).join(',');
 }
}
function cameraLabel(x){
 return [...new Set([x.values['IP address'],x.Label,x.Archived?'Archived':''].filter(Boolean).map(t=>t.trim()))].join(' · ');
}
function cameraPicker(trigger,current,choose){
 const popup=el('dialog',null,'cameraPicker'),input=el('input'),results=el('div',null,'cameraOptions');
 popup.setAttribute('aria-label','Choose camera');
 input.type='search';input.autocomplete='off';input.placeholder='Search IP, name or location';
 input.setAttribute('aria-label',input.placeholder);input.autofocus=true;
 const close=()=>popup.close();
 const header=group('cameraSearch',input,btn('×',close,'link'));
 header.lastChild.setAttribute('aria-label','Close');
 popup.append(header,results);document.body.append(popup);
 const items=activeCams().map(x=>({id:String(x.Id),ip:x.values['IP address']||'',name:cameraLabel(x),location:x.values.Location||''}));
 items.sort((a,b)=>a.ip.localeCompare(b.ip,'en',{numeric:true})||a.name.localeCompare(b.name));
 let cursor,buttons;
 function highlight(index){
  if(!buttons.length)return;
  buttons[cursor]?.classList.remove('highlight');
  cursor=(index+buttons.length)%buttons.length;
  buttons[cursor].classList.add('highlight');
  buttons[cursor].scrollIntoView({block:'nearest'});
 }
 function draw(){
  const query=input.value.trim().toLowerCase();
  const rank=x=>x.ip===query||x.ip.split('.').pop()===query?0:x.ip.endsWith('.'+query)?1:x.ip.includes(query)?2:3;
  const shown=items.filter(x=>(x.name+' '+x.location).toLowerCase().includes(query));
  if(query)shown.sort((a,b)=>rank(a)-rank(b));
  else shown.unshift({id:'',name:'Unlinked'});
  results.replaceChildren();cursor=-1;
  buttons=shown.map(x=>{
   const b=btn(x.name,()=>{close();if(x.id!==current)choose(x.id)},'cameraOption');
   if(x.location)b.append(el('span',x.location));
   if(x.id===current)b.setAttribute('aria-current','true');
   results.append(b);return b;
  });
  if(!buttons.length)results.append(el('p','No matching cameras','muted'));
  highlight(query?0:Math.max(0,shown.findIndex(x=>x.id===current)));
 }
 input.oninput=draw;
 input.onkeydown=e=>{
  if(e.isComposing)return;
  if(e.key==='Escape'){e.preventDefault();close()}
  if(e.key==='Enter'){e.preventDefault();buttons[cursor]?.click()}
  if(e.key==='ArrowDown'||e.key==='ArrowUp'){e.preventDefault();highlight(cursor+(e.key==='ArrowDown'?1:-1))}
 };
 popup.onclick=e=>{if(e.target===popup){
  const r=popup.getBoundingClientRect();
  if(e.clientX<r.left||e.clientX>r.right||e.clientY<r.top||e.clientY>r.bottom)close();
 }};
 popup.onclose=()=>popup.remove();
 popup.showModal();
 const r=trigger.getBoundingClientRect(),height=Math.min(385,innerHeight-24);
 popup.style.height=height+'px';
 popup.style.left=Math.max(8,Math.min(r.left,innerWidth-popup.offsetWidth-10))+'px';
 popup.style.top=Math.max(8,Math.min(innerHeight-height-10,r.bottom+height+12<=innerHeight?r.bottom+4:r.top-height-4))+'px';
 draw();input.focus({preventScroll:true});
}
function channelTable(sheet){
 const panel=group('ccpanel'),table=tableFor(['Channel','Connection','Camera / name','IP address','Location',edit?'Action':'']);
 const redraw=()=>{dirty=true;panel.replaceChildren();fill()};
 function appendRows(n,type){
  if(!Number.isSafeInteger(n)||n<1||n>256){warn('Add 1 to 256 channels at a time.');return}
  const max=Number(overview['Total channels']||0);
  if(max&&db.Channels.length+n>max){warn('Not enough available channels. Check Total channels.');return}
  const used=new Set(db.Channels.map(x=>Number(x.Values['Channel number'])));
  for(let i=1;n>0;i++){
   if(used.has(i))continue;
   const row=fresh();row.Values={'Channel number':String(i),Connection:type};db.Channels.push(row);n--;
  }
  warn('');redraw();
 }
 function fill(){
  panel.append(summary());
  if(edit){
   const qty=el('input');qty.type='number';qty.min=1;qty.max=256;qty.value=1;qty.setAttribute('aria-label','Quantity');
   panel.append(group('line',el('b','Quantity'),qty,btn('+ Channel',()=>appendRows(Number(qty.value),'Channel'),'secondary'),btn('+ Plug & Play',()=>appendRows(Number(qty.value),'Plug & Play'),'secondary')));
   panel.append(el('p','Use Quantity to add rows. Select a saved camera for a shared IP, or leave it unlinked and enter the IP manually.','muted'));
  }
  while(table.rows.length>1)table.deleteRow(1);
  for(const row of db.Channels){
   const v=row.Values,pp=v.Connection==='Plug & Play',cam=get(v.Camera);
   function input(key,number=false){
    const a=el('input');a.value=v[key]||'';a.disabled=!edit;a.placeholder=key;
    a.setAttribute('aria-label',key);if(number){a.type='number';a.min=1}
    a.oninput=()=>{v[key]=a.value;dirty=true};return a;
   }
   const connection=el('select');connection.setAttribute('aria-label','Connection');connection.disabled=!edit;
   for(const name of ['Channel','Plug & Play'])connection.add(new Option(name,name));
   connection.value=v.Connection||'Channel';
   connection.onchange=()=>{
    if(!confirm('Change connection and clear this channel’s camera details and individual grants?')){connection.value=v.Connection;return}
    clearGrants(row);row.Values={'Channel number':v['Channel number'],Connection:connection.value};redraw()
   };
   const pick=btn(cam?cameraLabel(cam):v.Camera?'Unavailable':'Unlinked',()=>cameraPicker(pick,v.Camera||'',choice=>{
    if((v.Camera||v['Camera IP']||v['Camera name']||v.Location)&&!confirm('Replace this channel’s existing camera details? Channel permissions remain assigned.'))return;
    row.Values={'Channel number':v['Channel number'],Connection:'Channel',Camera:choice};redraw();
   }),'cameraChoice');
   pick.disabled=!edit;pick.setAttribute('aria-haspopup','dialog');pick.title=pick.textContent;
   const device=pp?input('Camera name'):group('ccstack',pick,...(cam?[link('Open camera',href(cam))]:[input('Camera name')]));
   cells(table,input('Channel number',true),connection,device,pp?'N/A':cam?cam.values['IP address']:input('Camera IP'),cam?cam.values.Location:input('Location'),edit?btn('Remove',()=>{
    if(!confirm('Remove this channel and its individual grants on save?'))return;
    clearGrants(row);db.Channels.splice(db.Channels.indexOf(row),1);redraw();
   },'link danger'):'');
  }
  panel.append(group('scroll',table));if(!db.Channels.length)panel.append(el('div','No channels yet.','empty'));
 }
 sheet.append(panel);fill();
}
function matrix(row,box){
 const v=row.Values,wrap=el('div',null,'matrix');
 const channels=db.Channels.map(r=>({Key:r.Key,n:r.Values['Channel number'],name:get(r.Values.Camera)?.Label||r.Values['Camera name']||r.Values['Camera IP']||r.Values.Connection})).sort((a,b)=>Number(a.n)-Number(b.n));
 function change(){
  dirty=true;draw();
 }
 function preset(mode){
  v.Access=mode==='Full'?'Full':'Custom';
  for(const right of rights)v[right]=mode==='Full'||mode===right?'*':'';
  change();
 }
 function draw(){
  wrap.replaceChildren();
  const info=group('line');
  if(v.Access==='Full')info.append(el('b','Full recorder permissions'));
  for(const right of rights)info.append(el('span',right+' · '+scope(v[right],channels),'tag'));
  wrap.append(info);
  if(edit){
   const actions=group('line');
   for(const [title,mode] of [['Full permissions','Full'],['Live view all','Live'],['Playback all','Playback'],['Clear all','None']])
    actions.append(btn(title,()=>preset(mode),'secondary'));
   wrap.append(actions);
   const start=el('input'),end=el('input'),which=el('select');
   for(const [a,title] of [[start,'From'],[end,'To']]){a.type='number';a.min=1;a.placeholder=title;a.setAttribute('aria-label',title)}
   for(const r of rights)which.add(new Option(r,r));
   which.setAttribute('aria-label','Permission');
   wrap.append(group('line',which,start,end,btn('Add range',()=>{
    const first=Number(start.value),last=Number(end.value),range=channels.filter(c=>+c.n>=first&&+c.n<=last);
    if(!Number.isInteger(first)||!Number.isInteger(last)||first<1||!range.length){warn('Enter a range that includes saved or newly added channels.');return}
    if(v[which.value]!=='*')v[which.value]=[...new Set([...asList(v[which.value]),...range.map(x=>x.Key)])].join(',');
    warn('');change();
   },'secondary')));
   wrap.append(el('p','All includes future channels. Ranges add to current selections. Clear all before replacing them.','muted'));
  }
  const table=tableFor(['Channel','Camera',...rights]);
  function toggle(r,key,checked){
   v.Access='Custom';
   if(!key)v[r]=checked?'*':'';
   else{
    const selected=new Set(v[r]==='*'?channels.map(x=>x.Key):asList(v[r]));
    if(checked)selected.add(key);else selected.delete(key);
    v[r]=Array.from(selected).join(',');
   }
   change();
  }
  for(const c of [{Key:'',n:'All',name:'All cameras'},...channels]){
   const name=c.Key?channelName(c.n):'All';
   const checks=rights.map(r=>{
    const a=el('input');a.type='checkbox';a.setAttribute('aria-label',name+' '+r);a.disabled=!edit;
    a.checked=v[r]==='*'||!!c.Key&&asList(v[r]).includes(c.Key);
    if(!c.Key&&v[r]&&v[r]!=='*')a.indeterminate=true;
    a.onchange=()=>toggle(r,c.Key,a.checked);return a;
   });
   cells(table,name,c.name,...checks);
  }
  wrap.append(group('scroll',table));
 }
 box.append(wrap);draw();
}
function hddSummary(sheet){
 const line=el('p',null,'muted');sheet.append(line);
 function update(){
  let count=0,total=0,partial=false;
  for(const row of db['HDD & storage']){
   const q=Number(row.Values['HDD quantity']),n=Number(row.Values['Capacity per drive (TB)']);
   if(!q||!n)partial=true;
   count+=q||0;total+=q*n||0;
  }
  line.textContent=count+' drives · '+Number(total.toFixed(3))+' TB raw storage'+(partial?' · Incomplete details':'');
 }
 sheet.oninput=update;update();
}

const devices=[
 ...s.hosts.map(x=>({key:'server-'+x.Id,name:'Server · '+x.Label,url:'/servers/'+x.Id,archived:x.Archived})),
 ...s.targets.map(x=>({key:'asset-'+x.Id,name:labels[x.Kind]+' · '+x.Label+(x.ip?' · '+x.ip:''),url:href(x),archived:x.Archived}))
];
for(const d of devices)if(d.archived)d.name+=' (archived)';
let selected=1;
function ports(sheet){
 const count=Number(overview['Total ports']);
 if(!Number.isInteger(count)||count<1||count>1024){
  sheet.append(el('p','Enter Total ports (1–1024) on Overview to display the port map. Port documentation is optional.','muted'));return;
 }
 if(selected>count)selected=1;
 const rows=db.Ports,byNumber=new Map(rows.map(r=>[Number(r.Values['Port number']),r]));
 const info=el('div',null,'line'),map=el('div',null,'portmap'),grid=group('fields'),details=group('line');
 sheet.append(info,el('p','Select a port to view or edit it. Unknown means it has not been classified.','muted'),map,details,grid);
 const state=v=>v.Status||(v['Connected device']||v['Manual device']?'Used':'Unknown');
 const target=v=>devices.find(d=>d.key===v['Connected device']);
 const row=byNumber.get(selected)||fresh();row.Values['Port number']=String(selected);
 const v=row.Values;
 function refresh(){
  const stats={Used:0,Available:0,Reserved:0,Disabled:0,Unknown:0};
  for(let n=1;n<=count;n++){
   const data=byNumber.get(n)?.Values||{},status=state(data),b=map.children[n-1];
   stats[status]++;b.dataset.state=status;b.title=[status,target(data)?.name,data['Manual device'],data['Port label'],data.VLAN?'VLAN '+data.VLAN:''].filter(Boolean).join(' · ');
   b.setAttribute('aria-label','Port '+n+' · '+b.title);
  }
  info.replaceChildren(...Object.entries(stats).map(([name,total])=>el('span',name+' · '+total,'tag')));
  details.replaceChildren(el('h3','Port '+selected+' · '+state(v)));
  const d=target(v);if(d)details.append(link(d.name,d.url));
  if(edit&&byNumber.has(selected))details.append(btn('Clear port',()=>{
   if(confirm('Clear documentation for port '+selected+' on save?')){rows.splice(rows.indexOf(row),1);dirty=true;render()}
  },'link danger'));
 }
 for(let n=1;n<=count;n++){
  const b=btn(String(n),()=>{selected=n;render()},'secondary');b.setAttribute('aria-pressed',String(n===selected));map.append(b);
 }
 for(const spec of s.fields.Ports.split('|').slice(1))grid.append(field(row,spec));
 grid.addEventListener('input',()=>{
  if(!byNumber.has(selected)){rows.push(row);byNumber.set(selected,row)}
  refresh();
 });
 refresh();
}
const holeRows=new Set();
const useHoles=r=>holeRows.has(r.Key)||!!(r.Values['Start hole']||r.Values['Hole count']);
function rackImport(sheet){
 const input=el('input');input.type='file';input.accept='.json';input.hidden=true;
 input.onchange=async()=>{
  const file=input.files[0];input.value='';if(!file)return;
  try{
   if(file.size>250000)throw Error();
   const data=JSON.parse(await file.text()),name=data.name,size=data.units;
   if(typeof name!=='string'||!name.trim()||!Number.isInteger(size)||size<1||size>128||!Array.isArray(data.equipment)||!data.equipment.length)throw Error();
   const same=v=>v.trim().toLowerCase()===name.trim().toLowerCase();
   if(current&&!same(current.Label)||!current&&overview['Cabinet name']&&!same(overview['Cabinet name'])){warn('Open the matching cabinet first.');return}
   if(!current&&list.some(x=>x.Kind==='racks'&&same(x.Label))){warn('Cabinet already exists. Open it to import this layout.');return}
   const used=new Set();
   const rows=data.equipment.map(({start,count,label})=>{
    if(typeof label!=='string'||!label.trim()||!Number.isInteger(start)||!Number.isInteger(count)||count<1||start<1||start+count-1>size*3)throw Error();
    for(let i=start;i<start+count;i++){if(used.has(i))throw Error();used.add(i)}
    const r=fresh();r.Values={'Start hole':String(start),'Hole count':String(count),'Manual name':label};return r;
   });
   if(!confirm(name+' · '+size+'U · '+rows.length+' entries. Replace '+db.Equipment.length+' equipment rows including device links and row notes? Review before Save.'))return;
   for(const [key,value] of Object.entries({'Cabinet number':data.number,Building:data.building,Location:data.location,Brand:data.brand,Model:data.model,'Serial number':data.serial})){
    if(!overview[key]&&typeof value==='string')overview[key]=value;
   }
   overview['Cabinet name']=name;overview['Rack size (U)']=String(size);
   db.Equipment=rows;dirty=true;tab='Equipment';history.replaceState(null,'','#Equipment');render();
   warn('Layout loaded for review. Click Save to apply.');
  }catch{warn('Invalid layout. Check rack size, names and overlapping hole ranges.')}
 };
 sheet.append(input,btn('Import layout',()=>input.click(),'secondary'));
}
function rackView(sheet){
 const panel=el('div');sheet.append(panel);
 function draw(){
  const size=Number(overview['Rack size (U)']),slots=new Map();
  panel.replaceChildren();
  if(!Number.isInteger(size)||size<1||size>128){panel.append(el('p','Enter a rack size of 1–128 U to display capacity.','muted'));return}
  for(const {Values:v} of db.Equipment){
   const holes=!!(v['Start hole']||v['Hole count']);
   const a=v[holes?'Start hole':'Start U'],h=v[holes?'Hole count':'Height (U)'];
   if(!a&&!h)continue;
   const factor=holes?1:3,start=(Number(a)-1)*factor+1,height=Number(h||1)*factor;
   if(!Number.isInteger(Number(a))||!Number.isInteger(Number(h||1))||start<1||height<1||start+height-1>size*3){panel.append(el('p','Check the range. This cabinet has '+size+' U or '+size*3+' holes.','danger'));return}
   const d=devices.find(x=>x.key===v.Device);
   const item={name:d?.name||v['Manual name']||'Occupied',url:d?.url};
   for(let i=start;i<start+height;i++){
    if(slots.has(i)){panel.append(el('p','Overlap at hole '+i,'danger'));return}
    slots.set(i,item);
   }
  }
  const units=new Set([...slots.keys()].map(i=>Math.ceil(i/3))).size;
  panel.append(group('line',...['Total U · '+size,'Used U · '+units,'Available U · '+(size-units),'Used holes · '+slots.size,'Free holes · '+(size*3-slots.size)].map(t=>el('span',t,'tag'))));
  const map=group('rackView');
  for(let i=size;i>0;i--){
   const parts=el('div');
   for(let end=i*3;end>i*3-3;){
    const d=slots.get(end);let first=end;
    while(first>i*3-2&&slots.get(first-1)===d)first--;
    const text=(first===end?first:first+'–'+end)+' · '+(d?.name||'Free');
    parts.append(group('line',d?.url?link(text,d.url):el('span',text)));end=first-1;
   }
   map.append(group([0,1,2].some(n=>slots.has(i*3-n))?'occupied':'free',el('b','U'+i),parts));
  }
  panel.append(map);
 }
 sheet.addEventListener('input',draw);draw();
}
function pbxImport(sheet){
 const file=el('input');file.type='file';file.accept='.json';file.hidden=true;
 const load=btn('Import PBX inventory',()=>file.click(),'secondary');
 file.onchange=async()=>{
  const src=file.files[0];file.value='';if(!src)return;
  try{
   if(src.size>1500000)throw Error();
   const data=JSON.parse(await src.text());
   if(busy||data.format!=='IMGR-PBX-1'||!Array.isArray(data.extensions)||!Array.isArray(data.devices))throw Error();
   const detailsOnly=!!(db.Extensions.length||db.Phones.length);
   if(detailsOnly&&!data.details){warn('Import requires empty Extensions and Phones tabs. Existing rows were kept.');return}
   const ids=new Map(),seen=new Set();
   const clean=v=>{if(typeof v!=='string'||v.length>512)throw Error();return v.trim()};
   const extensions=data.extensions.map(x=>{
    const number=clean(x.ExtensionNumber),row=fresh();
    if(!/^[0-9]{1,7}$/.test(number)||ids.has(number))throw Error();
    ids.set(number,row.Key);
    row.Values={'Extension number':number,Type:clean(x.Type),'Caller ID name':clean(x.CallerIDName),'Caller ID':clean(x.CallerID)};
    return row;
   });
   const phones=data.devices.map(x=>{
    const mac=clean(x.mac).toLowerCase(),number=clean(x.extension),row=fresh();
    if(!/^[a-f0-9]{12}$/.test(mac)||seen.has(mac)||number&&!ids.has(number))throw Error();
    seen.add(mac);
    row.Values={'MAC address':mac,Manufacturer:clean(x.manufacturer),Model:clean(x.model),'IP address':clean(x.ip),Extension:ids.get(number)||''};
    return row;
   });
   const brand=clean(data.brand),model=clean(data.model);
   const details={},allowed=new Set('Serial number|Hardware version|Firmware version|Max extensions|LAN type|LAN MAC address|IP address|LAN subnet mask|LAN gateway|LAN preferred DNS|LAN alternative DNS|LAN IP address 2|LAN subnet mask 2|WAN type|WAN MAC address|WAN IP address|WAN subnet mask|WAN preferred DNS|WAN alternative DNS|Snapshot time|Snapshot uptime|Extensions at snapshot|WAN gateway'.split('|'));
   if(data.details!==undefined){
    if(!data.details||typeof data.details!=='object'||Array.isArray(data.details))throw Error();
    for(const [key,value] of Object.entries(data.details)){
     if(!allowed.has(key)||!clean(value)||value.length>150)throw Error();
     details[key]=clean(value);
    }
    if(!details['Serial number'])throw Error();
    if(overview['Serial number']&&overview['Serial number'].trim().toUpperCase()!==details['Serial number'].toUpperCase()){
     warn('Serial number mismatch. No changes made.');return;
    }
   }
   const promptText=detailsOnly?'Keep all existing phones and extensions.':'Load '+extensions.length+' extensions and '+phones.length+' devices.';
   if(!confirm(promptText+(data.details?' Update supplied device and network fields for '+brand+' '+model+' ('+details['Serial number']+')?':'')+' Click Save to apply.'))return;
   Object.assign(overview,details);
   overview['PBX name']||=brand+' '+model;overview.Brand||=brand;overview.Model||=model;
   if(!detailsOnly){db.Extensions=extensions;db.Phones=phones;}
   dirty=true;render();warn(detailsOnly?'Device details loaded. Directory kept. Review and click Save.':'Loaded for review. Save all tabs when ready.');
  }catch{warn('Invalid PBX inventory. Check file format, extension numbers and MAC addresses.')}
 };
 sheet.append(file,load);
}
function pbxTable(sheet,head){
 const phones=tab==='Phones',rows=db[tab],exts=new Map(db.Extensions.map(r=>[r.Key,r.Values]));
 const search=el('input'),filter=el('select'),box=group('scroll'),summary=el('p',null,'muted'),detail=el('div');
 search.placeholder='Search numbers, names or devices';
 for(const name of ['All','Linked','Unlinked',...(phones?['Missing IP']:[])])filter.add(new Option(name,name));
 function show(row){
  detail.replaceChildren();
  const grid=group('fields');
  for(const spec of s.fields[tab].split('|')){const input=field(row,spec);if(input)grid.append(input)}
  grid.oninput=draw;
  const controls=group('actions',btn('Close details',()=>detail.replaceChildren(),'secondary'));
  if(edit)controls.append(btn('Remove',()=>{
   if(!phones&&db.Phones.some(x=>x.Values.Extension===row.Key)){warn('Unlink this extension from its devices first.');return}
   if(confirm('Remove this row on save?')){rows.splice(rows.indexOf(row),1);dirty=true;render()}
  },'link danger'));
  detail.append(grid,controls);detail.scrollIntoView({block:'nearest'});
 }
 function draw(){
  const table=tableFor(phones?['MAC address','Manufacturer','Model','IP address','Extension','Caller ID name','']:['Extension','Caller ID name','Employee','Department','Devices','']);
  let count=0;
  for(const row of rows){
   const v=row.Values,e=phones?exts.get(v.Extension):v;
   const targets=phones?[]:db.Phones.filter(x=>x.Values.Extension===row.Key);
   const linked=phones?!!e:targets.length>0;
   if(filter.value==='Linked'&&!linked||filter.value==='Unlinked'&&linked||filter.value==='Missing IP'&&v['IP address'])continue;
   const values=phones?[v['MAC address'],v.Manufacturer,v.Model,v['IP address'],e?.['Extension number'],e?.['Caller ID name']]:[v['Extension number'],v['Caller ID name'],v['Employee name'],v.Department,targets.map(x=>x.Values['MAC address']).join(', ')];
   if(!values.join(' ').toLowerCase().includes(search.value.toLowerCase().trim()))continue;
   count++;cells(table,...values,btn('Details',()=>show(row),'link'));
  }
  summary.textContent=count+' of '+rows.length;box.replaceChildren(table);
 }
 if(edit)head.append(btn('+ Add row',()=>{const row=fresh();rows.push(row);dirty=true;filter.selectedIndex=0;search.value='';draw();show(row)},'secondary'));
 search.oninput=draw;filter.onchange=draw;sheet.append(group('line',search,filter),summary,detail,box);draw();
}
function render(){
 nav.replaceChildren();pane.replaceChildren();
 if(!sections.includes(tab))tab='Overview';
 for(const section of sections){
  const button=btn(k==='computers'&&section==='Maintenance'?'Corrective Maintenance':section,()=>{tab=section;history.replaceState(null,'','#'+encodeURIComponent(tab));render()},section===tab?'picked':'');
  if(section!=='Overview'&&db[section].length)button.append(el('span',db[section].length));
  nav.append(button);
 }
 const single=tab==='Overview',sheet=el('section',null,'sheet'),head=group('spread',el('h2',tab));pane.append(sheet);sheet.append(head);
 if(k==='computers'&&tab==='Source history'){
  for(const r of db[tab]){
   const details=el('details');details.append(el('summary','Original record · '+r.Values.Year));
   for(const [key,val] of Object.entries(JSON.parse(r.Values['Original record'])))details.append(group('line',el('b',key),el('span',val??'—')));
   sheet.append(details);
  }
  return;
 }
 if(k==='computers'&&tab==='Assignment History'&&edit){
  head.append(btn('Transfer',()=>{
   const next=fresh(),form=el('dialog'),fields=['Employee name','Department','Login name'];
   form.append(el('h2','Transfer computer'));
   for(const spec of [...fields,'Assignment date:date','Issue condition','Handover notes:long'])form.append(field(next,spec));
   form.append(btn('Apply transfer',()=>{
    const date=next.Values['Assignment date'];
    if(!date||!next.Values['Employee name']?.trim()){alert('Enter employee and assignment date.');return}
    let prev=db[tab].find(r=>!r.Values['Return date']);
    if(prev?.Values['Assignment date']>date){alert('Check transfer date.');return}
    if(!confirm('Update Overview and close the previous assignment? Press Save afterwards.'))return;
    if(!prev&&fields.some(f=>overview[f])){prev=fresh();for(const f of fields)prev.Values[f]=overview[f]||'';db[tab].push(prev)}
    if(prev)prev.Values['Return date']=date;
    for(const f of fields)overview[f]=next.Values[f]||'';
    db[tab].push(next);dirty=true;form.close();render();
   }),btn('Cancel',()=>form.close(),'secondary'));
   form.onclose=()=>form.remove();document.body.append(form);form.showModal();
  }));
  sheet.append(el('p','Use Transfer to change employees. Save to confirm the new assignment.','muted'));
 }
 if(k==='docs'&&single){
  if(current){
   const files=group('');files.append(el('h3','Attachments · '+s.files.length));
   if(edit)files.append(el('p','PDF, DOCX, PNG or JPEG · 5 MB per file. Upload only trusted files.','muted'));
   attachments(db.Overview[0],files);sheet.append(files);
  }else sheet.append(el('p','Save once to attach files.','muted'));
  if(reading){
   head.firstChild.textContent=overview['Document title']||'Preview';
   sheet.append(el('p',['Category','Status','Revision','Owner','Last reviewed','Tags'].filter(f=>overview[f]).map(f=>f+' · '+overview[f]).join('  /  '),'muted'));
   for(const key of ['Summary','Instructions','Verification','Rollback'])if(overview[key]){
    const text=el('p',overview[key]);text.dir='auto';text.style.whiteSpace='pre-wrap';text.style.overflowWrap='anywhere';
    sheet.append(el('h3',key),text);
   }
   for(const r of db['Related devices']){
    const d=devices.find(x=>x.key===r.Values.Device);
    if(d)sheet.append(group('line',link(d.name,d.url),el('span',r.Values.Purpose||'')));
   }
   return;
  }
  sheet.append(el('p','Admin only. Keep passwords and license keys in their protected fields.','muted'));
 }
 if(single&&cloudSection){
  const account=get(overview['Provider account']);
  sheet.append(el('p','Expiry date creates a Renewals alert one calendar month in advance, including auto-renewing items. Leave blank if there is no expiry.','muted'));
  if(k==='providers')sheet.append(el('p','Use a descriptive label without credentials. Link this account from each service that uses it.','muted'));
  else if(account)sheet.append(group('line',link('Open account · '+account.Label,href(account)),el('span',account.Archived?'Archived account':s.admin?'Leave Username and Password blank to use the linked account. Enter separate credentials only if needed.':'','muted')));
  else sheet.append(el('p','Choose a shared provider account or enter service details directly.','muted'));
  if(current){
   const matches=list.filter(x=>!x.Archived&&['Provider account','Hosting','Domain','SSL certificate'].some(f=>x.values[f]===String(s.id)));
   if(matches.length)sheet.append(group('line',el('b','Linked records'),...matches.map(x=>link(s.titles[x.Kind]+' · '+x.Label,href(x)))));
  }
 }
 if(single&&k==='printers'&&overview.Connection!=='IP'&&overview['IP address'])sheet.append(el('p','Saving without an IP connection will remove the previous IP address. Select IP to keep it.','muted'));
 if(single&&s.links.length)for(const x of s.links)sheet.append(group('line',el('b',x.Kind==='racks'?'Cabinet':'Powered by'),link(x.Label+(x.Archived?' (archived)':''),href(x)),el('span',x.hole?'Hole '+x.hole:x.position?(x.Kind==='racks'?'U':'Outlet ')+x.position:'')));
 if(single&&power.includes(k)&&k!=='racks')sheet.append(el('p','Assign cabinet space under Cabinets & Racks → Equipment.','muted'));
 if(k==='racks'&&(single||tab==='Equipment')){
  if(edit)rackImport(sheet);
  sheet.append(el('p','Count from the bottom. 1 U = 3 holes. Available U counts only fully empty units. Leave both fields blank for unmounted equipment.','muted'));
  rackView(sheet);
 }
 if(k==='pbx'&&single){
  const linked=db.Phones.filter(r=>r.Values.Extension);
  sheet.append(group('line',...['Extensions · '+db.Extensions.length,'Devices · '+db.Phones.length,'Linked devices · '+linked.length,'Unlinked extensions · '+(db.Extensions.length-new Set(linked.map(x=>x.Values.Extension)).size)].map(x=>el('span',x,'tag'))));
  if(edit)pbxImport(sheet);
 }
 if(k==='pbx'&&['Extensions','Phones'].includes(tab)){pbxTable(sheet,head);return}
 if(tab==='Ports'){ports(sheet);return}
 if(single&&k==='switches')sheet.append(el('p','Total ports includes uplinks. Port assignments are optional and do not configure the switch.','muted'));
 if(single&&k==='plans'){
  notePlan();
  function notePlan(){
   sheet.append(el('p','Annual subscription · Set dates once for all linked accounts. Renewals highlights the next 30 days.','muted'));
   if(current){
    const accounts=members(s.id);
    sheet.append(group('line',el('b','Linked accounts · '+accounts.length),...accounts.map(x=>link(x.Label,href(x)))));
   }
  }
 }
 if(single&&k==='mail'){
  const plan=get(overview.Subscription);
  if(plan)sheet.append(group('line',link(plan.Label,href(plan)),el('span',plan.Archived?'Archived · reminders paused':'Expiry: '+(plan.values['Expiry date']||'—')+' · Renewal: '+(plan.values['Renewal date']||'—'))));
  else sheet.append(el('p','Create a subscription under Email subscriptions, then select it here. Add everyone using this mailbox under Employees.','muted'));
 }
 if(single&&k==='licenses')sheet.append(el('p','Annual dates appear in Renewals. One-time purchases have no renewal reminder. Save the key to enable Show and Copy.','muted'));
 if(tab==='Channels'){channelTable(sheet);return}
 if(tab==='HDD & storage'){
  sheet.append(group('fields',field(db.Overview[0],'Total HDD (TB):capacity')));
  if(!db[tab].length)return;
  sheet.append(el('h3','Existing drive details'));
  hddSummary(sheet);
 }
 if(k==='recorders'&&single)sheet.append(summary());
 if(k==='cameras'&&single&&current){
  const line=group('line',el('b','Linked recorders'));
  for(const rec of list.filter(x=>x.Kind==='recorders'&&!x.Archived))for(const ch of rec.channels.filter(c=>c.camera===String(s.id)))line.append(link(rec.Label+' / '+channelName(ch.n),href(rec)+'#Channels'));
  if(line.children.length===1)line.append(el('span','No links yet. Assign this camera from a recorder’s Channels tab.','muted'));
  sheet.append(line);
 }
 if(!single&&edit)head.append(btn(tab===usersTab?'+ Add user':tab==='HDD & storage'?'+ Add drive group':'+ Add row',()=>{db[tab].push(fresh());dirty=true;render();pane.lastChild.lastChild.scrollIntoView({block:'nearest'})},'secondary'));
 const note=t=>sheet.append(el('p',t,'muted'));
 if(tab===usersTab)note('User type is a label. Select rights below for each login. These settings document access only.');
 if(tab==='HDD & storage')note('Group drives of equal size together. Use another group for a different capacity.');
 if(single&&k==='controllers')note('Choose a server account to reuse its credentials, or record a separate controller login. Use Open server to view the linked account.');
 if(single&&k==='aps')note('Select a site for managed Wi-Fi. Use Local SSIDs and Local accounts for standalone devices or exceptions.');
 if(tab==='Accounts')note('Select the installed application for each login.');
 if(tab==='Maintenance'){
  const last=db[tab].map(r=>r.Values['Maintenance date']||'').sort().pop();
  note(db[tab].length+' visits · Last service: '+(last?last.split('-').reverse().join('/'):'—')+' · Total recorded cost: '+db[tab].reduce((n,r)=>n+(Number(r.Values['Cost'])||0),0).toFixed(3)+'');
 }
 if(!db[tab].length)sheet.append(el('div','No entries yet.','empty'));
 for(const row of db[tab]){
  const box=el('div',null,single?'':'record'),grid=group('fields');
  if(!single){
   const title=group('spread',el('h3',k==='docs'&&tab==='Related devices'?'Device '+(db[tab].indexOf(row)+1):tab==='Equipment'?(row.Values['Manual name']||'Equipment '+(db[tab].indexOf(row)+1)):k==='computers'&&tab==='Email & Printers'?'Connections · '+(db[tab].indexOf(row)+1):labelOf(tab,row)));
   if(edit)title.append(btn('Remove',()=>{if(confirm('Remove this row permanently when saved?')){db[tab].splice(db[tab].indexOf(row),1);dirty=true;render()}},'link danger'));
   box.append(title);
  }
  if(k==='racks'&&tab==='Equipment'){
   const v=row.Values,holes=useHoles(row),mode=el('select');
   mode.add(new Option('Rack units','U'));mode.add(new Option('Holes','Holes'));mode.value=holes?'Holes':'U';mode.disabled=!edit;
   mode.onchange=()=>{
    const keys=holes?['Start hole','Hole count']:['Start U','Height (U)'];
    if(keys.some(key=>v[key])&&!confirm('Clear the two position fields to enter new coordinates?')){mode.value=holes?'Holes':'U';return}
    keys.forEach(key=>delete v[key]);if(holes)holeRows.delete(row.Key);else holeRows.add(row.Key);
    dirty=true;render();
   };
   const l=el('label','Position unit');l.append(mode);grid.append(l);
  }
  for(const spec of s.fields[tab].split('|')){
   if(k==='recorders'&&single&&spec==='Total HDD (TB):capacity')continue;
   if(k==='pbx'&&single){
    const heading={'LAN type':'LAN','WAN type':'WAN','Snapshot time':'Status at capture (not live)','Notes':'Notes and warranty'}[spec.split(':')[0]];
    if(heading)grid.append(el('h3',heading,'wide'));
   }
   if(k==='racks'&&tab==='Equipment'&&(useHoles(row)?/^(Start U|Height)/:/^(Start hole|Hole count)/).test(spec))continue;
   if(/:(matrix|grant)$/.test(spec))continue;const node=field(row,spec);if(node)grid.append(node);
   if(k==='recorders'&&spec.split(':')[0]==='Total channels'){
    const used=db.Channels.length;
    for(const [name,count] of [['Used',used],['Available',remaining(overview['Total channels'],used)]]){
     const label=el('label',name),out=el('input');out.readOnly=true;out.id=name.toLowerCase();out.value=count;label.append(out);grid.append(label);
    }
   }
  }
  box.append(grid);sheet.append(box);
  if(power.includes(k)&&!single){
   const d=devices.find(x=>x.key===row.Values.Device);
   if(d)box.append(link('Open '+d.name,d.url));
  }
  if(tab===usersTab)matrix(row,box);
  if(tab==='Maintenance'||tab==='Assignment History')attachments(row,box);
 }
 if(single&&current&&['sites','ssids','credentials','controllers'].includes(k)){
  if(k!=='controllers')note(apSummary(linked));
  for(const type of [...new Set(linked.map(r=>r.Kind))])sheet.append(group('line',el('b',s.titles[type]),...linked.filter(r=>r.Kind===type).map(r=>link(r.Label,href(r)))));
 }
}
try{tab=decodeURIComponent(location.hash.slice(1))||tab}catch{}
render();
})();
