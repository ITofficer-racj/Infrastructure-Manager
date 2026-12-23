'use strict';
window.imgrSave=(()=>{
 let timer,notice;
 const clear=()=>{clearTimeout(timer);notice?.remove();notice=null};
 function popup(mode,message){
  clear();
  const parent=document.querySelector('dialog[open]')||document.body;
  const box=document.createElement('div');
  notice=box;box.className='savePopup '+mode;box.setAttribute('role',mode==='failure'?'alert':'status');
  const icon=document.createElement('span');icon.textContent=mode==='success'?'✓':mode==='failure'?'!':'…';
  const caption=document.createElement('strong');caption.textContent=message;
  box.append(icon,caption);
  if(mode==='failure'){
   const close=document.createElement('button');close.type='button';close.textContent='×';close.setAttribute('aria-label','Dismiss');close.onclick=clear;box.append(close);
  }
  parent.append(box);
  if(mode==='success')timer=setTimeout(clear,2900);
 }
 function error(e){
  popup('failure',e.message||'Save not confirmed. Check the record before retrying.');
 }
 const ok=()=>popup('success','Saved');
 document.addEventListener('input',()=>{if(notice?.classList.contains('success'))clear()},true);
 window.addEventListener('pageshow',e=>{if(e.persisted)clear()});
 function busy(node,flag){
  node.inert=flag;node.setAttribute('aria-busy',String(flag));
  if(flag)popup('pending','Saving…');
 }
 async function response(url,form){
  let r;
  try{r=await fetch(url,{method:'POST',body:form,signal:AbortSignal.timeout(60000),headers:{Accept:'application/json'}})}
  catch{throw Error('Save not confirmed. Check the record in another tab before retrying.')}
  if(r.redirected||r.status===401)throw Error('Session expired. Sign in again in another tab, then retry here.');
  if(r.status===409)throw Error('Not saved. This record changed. Compare it in a new tab before reloading.');
  if(r.status===403)throw Error('Not saved. Your account does not have edit access.');
  if(r.status===413)throw Error('Not saved. Request too large.');
  if(r.status===400){
   const type=r.headers.get('content-type')||'';
   const detail=type.startsWith('application/json')?await r.json().catch(()=>null):type.startsWith('text/plain')?await r.text():null;
   const text=typeof detail==='string'?detail.slice(0,280):'';
   throw Error('Not saved. '+(text||'Check your entries or sign in again in another tab.'));
  }
  if(!r.ok)throw Error('Save not confirmed (HTTP '+r.status+'). Check the record before retrying.');
  const data=await r.json().catch(()=>null);
  if(data?.saved!==true||!Number.isInteger(data.id)||data.id<=0)throw Error('No valid save confirmation. Check the record before retrying.');
  return data;
 }
 function move(url){
  // The receipt contains no input values or credentials.
  try{sessionStorage.setItem('imgr-receipt',JSON.stringify({path:url.split('#')[0],at:Date.now()}))}catch{}
  ok();location.replace(url);
 }
 try{
  const receipt=JSON.parse(sessionStorage.getItem('imgr-receipt'));
  sessionStorage.removeItem('imgr-receipt');
  if(receipt?.path===location.pathname&&Date.now()-receipt.at<20000)ok();
 }catch{}
 async function record(base,s,body,token){
  const form=new FormData();
  form.append('__RequestVerificationToken',token);
  form.append('id',Math.max(0,s.id));form.append('version',s.version);form.append('payload',JSON.stringify(body));
  const result=await response(base+'/save',form);
  if(result.version!==s.version+1||s.id>0&&result.id!==s.id)throw Error('Unexpected save revision. Check the record in another tab.');
  return result;
 }
 function accept(s,db,body,stored,result){
  s.version=result.version;
  for(const [name,rows] of Object.entries(db)){
   if(!Object.hasOwn(body,name)){db[name]=[];continue}
   for(const row of rows)for(const spec of s.fields[name].split('|')){
    const [field,type]=spec.split(':');
    if(type!=='secret')continue;
    const val=row.Values[field];
    if(val==='stored'||val?.startsWith('new:')){
     row.Values[field]='stored';stored.add(row.Key+field);
    }else{delete row.Values[field];stored.delete(row.Key+field)}
   }
  }
 }
 function connect(form){
  let sending=false;
  form.addEventListener('submit',async e=>{
   e.preventDefault();if(sending)return;
   const data=new FormData(form);
   sending=true;busy(form,true);
   try{
    await response(form.action,data);
    form.closest('dialog').close();
    move(location.pathname);
   }catch(ex){error(ex)}
   finally{busy(form,false);sending=false}
  });
  form.closest('dialog').addEventListener('cancel',e=>{if(sending)e.preventDefault()});
  form.closest('dialog').addEventListener('close',()=>{if(notice?.closest('dialog'))clear()});
 }
 const dialog=document.querySelector('dialog form');
 if(dialog)connect(dialog);
 return {busy,error,ok,record,accept,move};
})();
