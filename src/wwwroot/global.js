(()=>{
 const box=document.getElementById('globalFind');
 if(!box)return;
 const field=document.getElementById('globalTerm'),panel=document.getElementById('globalPanel');
 const results=document.getElementById('globalHits'),status=document.getElementById('globalCount');
 let timer,request;
 function close(){
  clearTimeout(timer);request?.abort();panel.hidden=true;results.replaceChildren();
 }
 function show(message){status.textContent=message;panel.hidden=false}
 function render(rows){
  const groups=new Map();
  for(const hit of rows){
   if(!groups.has(hit.group))groups.set(hit.group,[]);
   groups.get(hit.group).push(hit);
  }
  show(rows.length?rows.length+' matching record'+(rows.length===1?'':'s'):'No matches. Try a shorter name or part of an IP.');
  for(const [label,items] of groups){
   const section=document.createElement('section'),title=document.createElement('h3');
   title.textContent=label+' · '+items.length;section.append(title);results.append(section);
   let i=0;
   function draw(){
    const end=Math.min(items.length,i+6);
    while(i<end){
     const hit=items[i++],a=document.createElement('a'),name=document.createElement('strong'),info=document.createElement('span');
     a.href=hit.link;
     if(a.pathname===location.pathname)a.search=location.search==='?via=search'?'?via=results':'?via=search';
     name.dir='auto';name.textContent=hit.title;info.textContent=hit.detail;
     a.append(name,info);section.append(a);
    }
    if(i<items.length){
     const more=document.createElement('button');more.type='button';more.textContent='Show more · '+(items.length-i)+' remaining';
     more.onclick=()=>{more.remove();draw();section.querySelectorAll('a')[end]?.focus()};section.append(more);
    }
   }
   draw();
  }
 }
 function search(){
  close();
  const term=field.value.trim();
  if(term.length<2){show('Type at least 2 characters · IP, MAC, device, employee or extension');return}
  show('Searching…');
  timer=setTimeout(async()=>{
   const ctrl=request=new AbortController();
   try{
    const data=new URLSearchParams({term,__RequestVerificationToken:box.querySelector('input[type=hidden]').value});
    const response=await fetch('/global-search',{method:'POST',body:data,signal:ctrl.signal,redirect:'error',cache:'no-store'});
    if(!response.ok)throw Error();
    const hits=await response.json();
    if(!ctrl.signal.aborted)render(hits);
   }catch{if(!ctrl.signal.aborted)show('Search unavailable. Check your connection or sign in again.')}
  },260);
 }
 field.addEventListener('input',search);
 field.addEventListener('focus',()=>{if(panel.hidden)search()});
 field.addEventListener('click',()=>{if(panel.hidden)search()});
 document.addEventListener('keydown',e=>{
  if((e.ctrlKey||e.metaKey)&&e.key.toLowerCase()==='k'){
   e.preventDefault();field.focus();field.select();if(panel.hidden)search();return;
  }
  if(!box.contains(e.target)||panel.hidden)return;
  if(e.key==='Escape'){e.preventDefault();field.focus();close();return}
  const nodes=[...results.querySelectorAll('a,button')];
  if(!nodes.length)return;
  if(e.key==='Enter'&&e.target===field){e.preventDefault();nodes[0].click()}
  if(['ArrowDown','ArrowUp'].includes(e.key)){
   e.preventDefault();
   const i=nodes.indexOf(e.target);
   (nodes[i<0?(e.key==='ArrowDown'?0:nodes.length-1):i+(e.key==='ArrowDown'?1:-1)]||field).focus();
  }
 });
 document.addEventListener('pointerdown',e=>{if(!box.contains(e.target))close()});
 document.addEventListener('focusin',e=>{if(!box.contains(e.target))close()});
 window.addEventListener('pagehide',()=>{field.value='';close()});
})();
