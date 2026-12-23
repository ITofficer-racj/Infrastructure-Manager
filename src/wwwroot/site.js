const q=s=>document.querySelector(s),all=s=>document.querySelectorAll(s);
document.documentElement.classList.toggle("dark",localStorage.getItem("imgr-theme")==="dark");
q("#theme").onclick=()=>localStorage.setItem("imgr-theme",document.documentElement.classList.toggle("dark")?"dark":"light");
let bucket="";
function apply(){
 let count=0;
 all("tr[data-group]").forEach(r=>{
   r.hidden=(bucket!==""&&bucket!==r.dataset.group)||!Array.from(r.cells).slice(0,2).some(c=>c.textContent.toLowerCase().includes(q("#search").value.trim().toLowerCase()));
   if(!r.hidden)count++;
 });
 q("#empty").hidden=count>0;
 all(".stat").forEach(b=>b.setAttribute("aria-pressed",String(bucket===b.dataset.filter)));
}
all(".stat").forEach(b=>b.onclick=()=>{bucket=bucket===b.dataset.filter?"":b.dataset.filter;apply()});
if(q("#search")){
 q("#search").oninput=apply;
 q("#reset").onclick=()=>{bucket="";q("#search").value="";apply()};
}
const dialog=q("dialog");
if(dialog){
 const form=q("dialog form"),f=form.elements;
 q(".cancel").onclick=()=>dialog.close();
 dialog.onclose=()=>form.reset();
 all("#new,.edit").forEach(b=>b.onclick=()=>{
   form.reset();
   const data=b.dataset,c=b.closest("tr")?.cells;
   if(c)f.id.value=data.id;
   if(f.role){
     f.login.readOnly=!!c;f.password.required=!c;q("#enable").hidden=!c;
     if(c){f.login.value=c[0].textContent;f.role.value=c[1].textContent;f.active.checked=data.active==="true"}
   }else if(c){
     f.namedItem("title").value=c[0].textContent;f.category.value=c[1].textContent;f.due.value=data.due;f.version.value=data.ver;
   }
   dialog.showModal();
 });
}
if(q("#toggleNav")){
 document.body.classList.toggle("fold",innerWidth<920||localStorage.getItem("imgr-fold")==="1");
 q("#toggleNav").onclick=()=>localStorage.setItem("imgr-fold",document.body.classList.toggle("fold")?"1":"0");
}

// Search only navigation destinations available in the signed-in workspace.
(()=>{
 const rail=document.getElementById('rail');
 if(!rail)return;
 const networkLink=rail.querySelector('a[href="/assets/firewalls"]');
 const switchLink=rail.querySelector('a[href="/assets/switches"]');
 if(networkLink&&switchLink){
  if(switchLink.classList.contains('here'))networkLink.classList.add('here');
  switchLink.remove();
 }
 const links=[...rail.querySelectorAll('a')];
 const aliases={
  '/':'تجديد انتهاء تذكير كفالة warranty reminders','/reports':'تقارير تقرير','/servers':'سيرفر خادم خوادم vm hyperv',
  '/activity':'سجل العمليات','/recycle':'محذوفات سلة المهملات trash delete','/users':'مستخدمين مستخدم صلاحيات',
  ups:'باور طاقة',pbx:'مقسم تلفون هاتف تحويلات yeastar phones extensions',printers:'طابعة طابعات برنتر حبر toner',
  firewalls:'شبكة شبكات نتورك',recorders:'مراقبة',cloud:'كلاود سحابة',internet:'انترنت خطوط isp',
  vpn:'في بي ان',nas:'سينولوجي تخزين نسخ احتياطي synology backup',controllers:'وايرلس wifi لاسلكي',
  mail:'ايميل بريد mailbox',licenses:'رخص تراخيص لايسنس',fingerprint:'بصمة بصمات'
 };
 const children={
  ups:[['ups','UPS','بطارية'],['racks','Cabinets & Racks','كبينة كبائن كابينة كابينات راك']],
  firewalls:[['firewalls','Firewalls','فاير وول فايروول جدار الحماية fortigate fortinet فورتيجيت fw'],['routers','Routers','راوتر'],['vlans','VLANs','فيلان'],['switches','Switches','سويتش سوتش سويتشات سوِتشات network switches']],
  recorders:[['recorders','NVR / DVR','مسجل تسجيل'],['cameras','Camera Inventory','كاميرا كاميرات']],
  cloud:[['hosting','Hosting','هوستنج هوستينج استضافة'],['providers','Provider Accounts','مزود'],['domains','Domains','دومين نطاق'],['dns','DNS','دي ان اس'],['certs','SSL Certificates','شهادة شهادات tls'],['websites','Websites & Subdomains','مواقع موقع']],
  controllers:[['controllers','Controllers','omada اومادا كونترولر'],['sites','Sites','سايت'],['aps','Access Points','اكسس بوينت ap'],['ssids','SSIDs','واي فاي'],['credentials','AP Credentials','حسابات نقاط الوصول']],
  mail:[['plans','Email Subscriptions','اشتراك اشتراكات microsoft 365']]
 };
 const norm=v=>v.toLowerCase().replace(/[أإآ]/g,'ا').replace(/ة/g,'ه').replace(/[\s\p{P}\p{M}ـ]/gu,'');
 const entries=[];
 for(const link of links){
  const key=link.pathname.replace(/^\/assets\//,'');
  const icon=link.querySelector('i');
  function add(name,href,keywords){
   entries.push({name,href,icon,terms:[name,keywords].map(norm)});
  }
  add(link.textContent.slice(icon?.textContent.length||0).trim(),link.getAttribute('href'),aliases[key]||'');
  for(const [slug,title,tags] of children[key]||[])add(title,'/assets/'+slug,tags);
 }
 const wrap=document.createElement('div'),input=document.createElement('input'),results=document.createElement('div');
 wrap.className='workspaceFind';input.type='search';input.placeholder='Search workspace';input.dir='auto';
 input.autocomplete='off';input.setAttribute('aria-label','Search workspace');
 results.id='workspaceResults';input.setAttribute('aria-controls',results.id);
 wrap.append(rail.querySelector('small'),input);rail.prepend(wrap,results);
 function filter(){
  const query=norm(input.value);results.replaceChildren();rail.scrollTop=0;
  for(const link of links)link.hidden=!!query;
  if(!query)return;
  const matches=entries.filter(e=>e.terms.some(t=>t.includes(query)));
  matches.sort((a,b)=>Number(b.terms[0].startsWith(query))-Number(a.terms[0].startsWith(query)));
  const seen=new Set();
  for(const e of matches){
   if(seen.has(e.href))continue;
   seen.add(e.href);
   const a=document.createElement('a');a.href=e.href;
   if(e.icon)a.append(e.icon.cloneNode(true));
   a.append(e.name);results.append(a);
  }
  if(!seen.size)results.textContent='No matching sections';
 }
 input.addEventListener('input',filter);
 input.addEventListener('keydown',e=>{
  if(e.isComposing)return;
  const first=results.querySelector('a');
  if(e.key==='Escape'){input.value='';filter()}
  if(e.key==='Enter'&&first){e.preventDefault();first.click()}
  if(e.key==='ArrowDown'){e.preventDefault();(first||rail.querySelector('a:not([hidden])'))?.focus()}
 });
 window.addEventListener('pageshow',filter);
})();
