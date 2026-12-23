(()=>{
 const form=document.querySelector('#binForm'),filter=document.querySelector('#binFilter'),master=document.querySelector('#binAll');
 const rows=[...form.querySelectorAll('tbody input')];
 const selected=()=>rows.filter(x=>x.checked);
 function update(){
  const shown=rows.filter(x=>!x.closest('tr').hidden);
  master.checked=shown.length>0&&shown.every(x=>x.checked);
  master.indeterminate=!master.checked&&shown.some(x=>x.checked);
  document.querySelector('#binCount').textContent=selected().length+' selected';
 }
 filter.oninput=()=>{
  for(const x of rows){
   const row=x.closest('tr');
   row.hidden=!row.textContent.toLowerCase().includes(filter.value.trim().toLowerCase());
   if(row.hidden)x.checked=false;
  }
  update();
 };
 master.onchange=()=>{for(const x of rows)if(!x.closest('tr').hidden)x.checked=master.checked;update()};
 form.addEventListener('change',update);
 form.onsubmit=e=>{
  form.elements.selection.value=selected().map(x=>x.value).join(',');
  if(!form.elements.selection.value&&e.submitter?.value!=='empty'){e.preventDefault();alert('Select at least one record.')}
 };
 update();
})();
