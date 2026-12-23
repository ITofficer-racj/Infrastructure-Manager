(()=>{
 const $=id=>document.getElementById('ip'+id);
 const {version,networks,rules,devices,invalid,admin}=JSON.parse($('Manager').dataset.map);
 const el=(tag,text,cls)=>{const a=document.createElement(tag);if(text!=null)a.textContent=text;if(cls)a.className=cls;return a};
 const ip=n=>[24,16,8,0].map(i=>(n>>>i)&255).join('.');
 const inside=(n,r)=>n>=r.Start&&n<=r.End;
 const label=r=>ip(r.Start)+(r.Start===r.End?'':' – '+ip(r.End));
 const rulesAt=n=>rules.filter(r=>inside(n,r));
 const names=['All','Used','Duplicate','Reserved','DHCP','Excluded','Unrecorded'];
 const net=$('Net'),type=$('Type'),search=$('Search'),grid=$('Grid'),form=$('Rule');
 if(document.querySelector('main .notice')?.textContent.startsWith('✓ Saved'))window.imgrSave?.ok();
 const used=Object.keys(devices).map(Number);
 const others=used.filter(n=>!networks.some(r=>inside(n,r)));
 for(const r of networks)net.add(new Option(r.Name+' · '+r.Cidr,r.Key));
 net.add(new Option('Outside networks · '+others.length,'other'));
 net.add(new Option('All recorded addresses','all'));
 for(const t of [...new Set(Object.values(devices).flat().map(x=>x.Type))].sort())type.add(new Option(t,t));
 net.value=[...net.options].some(o=>o.value===sessionStorage.ipNet)?sessionStorage.ipNet:net.options[0].value;
 let filter='All',page=0,selected=null,shown=[],mixed=false,batches=[];
 function state(n){
  if(devices[n])return devices[n].length>1?'Duplicate':'Used';
  const rr=rulesAt(n);return rr.find(r=>r.Kind!=='DHCP')?.Kind||rr[0]?.Kind||'Unrecorded';
 }
 function link(x){
  const a=el('a',x.Name);a.href=x.Url;return a;
 }
 function detail(n,focus=false){
  selected=n;
  const box=$('Detail');box.replaceChildren();
  if(n==null){if(form){form.elements.start.value='';form.elements.end.value=''}box.append(el('p','Choose an address to view records and rules.','muted'));return}
  const flag=el('p',state(n));flag.dataset.state=state(n);
  box.append(el('h2',ip(n)),flag);
  if(state(n)==='Duplicate')box.append(el('p','Multiple inventory records. Review before making changes.'));
  for(const r of rulesAt(n))box.append(el('p',r.Kind+(r.Reason?' · '+r.Reason:'')));
  for(const d of devices[n]||[]){
   const block=el('div',null,'ipEntry');
   block.append(link(d),el('div',d.Type+' · '+d.Field,'muted'),el('div','MAC · '+(d.Mac||'—')),el('div','Location · '+(d.Location||'—')));
   box.append(block);
  }
  if(form){form.elements.start.value=ip(n);form.elements.end.value='';form.elements.reason.value=''}
  for(const b of grid.children)b.setAttribute('aria-pressed',String(+b.dataset.n===n));
  if(focus&&matchMedia('(max-width:1050px)').matches)$('Side').scrollIntoView({block:'start'});
 }
 function draw(){
  const pages=batches.length,slice=batches[page]||[];
  const long=mixed||!slice.length||(slice[0]>>>8)!==(slice.at(-1)>>>8);
  $('Heading').textContent=long?'Address map':ip(slice[0]).split('.').slice(0,3).join('.')+'.x';
  $('Info').textContent=shown.length+' matching addresses'+(slice.length?' · '+ip(slice[0])+' – '+ip(slice.at(-1)):'');
  grid.replaceChildren();grid.classList.toggle('mixed',long);
  for(const n of slice){
   const b=el('button',long?ip(n):String(n&255));
   b.type='button';b.dataset.n=n;b.dataset.state=state(n);
   b.title=[ip(n),state(n),...(devices[n]||[]).map(d=>d.Name),...rulesAt(n).map(r=>r.Kind)].join(' · ');
   b.setAttribute('aria-label',b.title);b.setAttribute('aria-pressed',String(n===selected));b.onclick=()=>detail(n,true);grid.append(b);
  }
  $('Page').textContent=pages?(page+1)+' / '+pages:'No results';
  $('Prev').disabled=page===0;$('Next').disabled=page+1>=pages;
 }
 function update(){
  const q=search.value.trim().toLowerCase(),r=networks.find(x=>x.Key===net.value);
  const compact=q.replace(/[:. -]/g,'');
  const exact=/^(?:\d{1,3}\.){3}\d{1,3}$/.test(q);
  mixed=!!q||!r;
  let values;
  if(q){
   const all=new Set(used);
   for(const network of networks){
    if(exact){
     const n=q.split('.').reduce((v,x)=>v*256+Number(x),0);
     if(inside(n,network)&&ip(n)===q)all.add(n);
    }else if(/^[\d.]+$/.test(q)){
     for(let i=network.Start;i<=network.End;i++)if(ip(i).includes(q))all.add(i);
    }
   }
   values=[...all].filter(n=>exact?ip(n)===q:ip(n).includes(q)||(devices[n]||[]).some(d=>
    [d.Name,d.Location,d.Mac].join(' ').toLowerCase().includes(q)||(compact.length>=4&&d.Mac.toLowerCase().replace(/[:. -]/g,'').includes(compact)))).sort((a,b)=>a-b);
  }else values=r?Array.from({length:r.End-r.Start+1},(_,i)=>r.Start+i):net.value==='other'?others:used;
  if(type.value)values=values.filter(n=>devices[n]?.some(x=>x.Type===type.value));
  const counts=Object.fromEntries(names.map(x=>[x,0]));
  shown=[];
  for(const n of values){
   const tags=['All',...rulesAt(n).map(r=>r.Kind)];
   if(devices[n])tags.push('Used');else if(tags.length===1)tags.push('Unrecorded');
   if(devices[n]?.length>1)tags.push('Duplicate');
   for(const k of tags)counts[k]++;
   if(tags.includes(filter))shown.push(n);
  }
  $('Stats').replaceChildren();
  for(const k of names){
   const b=el('button',k);b.dataset.state=k;b.setAttribute('aria-pressed',String(filter===k));
   b.append(el('strong',counts[k].toLocaleString('en-US')));
   b.onclick=()=>{filter=k;update()};$('Stats').append(b);
  }
  batches=[];
  for(const n of shown){
   const last=batches.at(-1);
   if(!last||last.length>=128||(!mixed&&(n>>>8)!==(last[0]>>>8)))batches.push([n]);else last.push(n);
  }
  page=0;draw();detail(shown.length===1?shown[0]:null);
 }
 $('Prev').onclick=()=>{page--;draw();detail(null)};$('Next').onclick=()=>{page++;draw();detail(null)};
 net.onchange=()=>{sessionStorage.ipNet=net.value;search.value='';filter='All';type.value='';update()};
 type.onchange=()=>{filter='All';update()};
 if(networks.length&&!rules.some(r=>r.Kind==='DHCP')){
  const p=el('p','No DHCP ranges recorded. Add them under Address details to keep those addresses separate.','muted');
  $('Rules').before(p);
 }
 let timer;search.oninput=()=>{clearTimeout(timer);timer=setTimeout(()=>{filter='All';update()},180)};
 $('Reset').onclick=()=>{type.value=search.value='';filter='All';update()};
 if(admin){
  for(const f of [form,$('New'),$('Delete')]){
   const v=el('input');v.type='hidden';v.name='version';v.value=version;f.append(v);
  }
  form.elements.kind.onchange=()=>form.elements.reason.required=form.elements.kind.value==='Reserved';
 }
 function line(text,action,key){
  const row=el('div',null,'ipEntry');row.append(el('span',text));
  if(admin){
   const b=el('button','Remove','link danger');
   b.onclick=()=>{
    if(!confirm('Remove '+text+'? Device records will stay unchanged.'))return;
    const f=$('Delete');f.elements.actionName.value=action;f.elements.key.value=key;f.requestSubmit();
   };row.append(b);
  }
  $('Rules').append(row);
 }
 for(const r of networks){
  line(r.Name+' · '+r.Cidr+' · '+(r.End-r.Start+1)+' usable','removeNetwork',r.Key);
  for(const x of rules.filter(x=>inside(x.Start,r)))line(x.Kind+' · '+label(x)+(x.Reason?' · '+x.Reason:''),'removeRule',x.Key);
 }
 if(invalid.length){
  $('Errors').hidden=false;
  for(const d of invalid){const p=el('p',d.Type+' · '+d.Field+' · ');p.append(link(d));$('Errors').append(p)}
 }
 update();
})();
