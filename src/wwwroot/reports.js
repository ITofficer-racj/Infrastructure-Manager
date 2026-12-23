'use strict';
document.querySelector('#reportChoice').onchange=e=>location.assign('/reports?report='+encodeURIComponent(e.target.value));
const filters=document.querySelector('#filters');
filters.addEventListener('input',()=>{
 const f=filters.elements;
 if(f.from)f.to.min=f.from.value;
 const selected=filters.querySelectorAll('[name=col]:checked').length;
 filters.querySelector('summary').textContent='Columns · '+selected+' of '+filters.querySelectorAll('[name=col]').length;
 document.querySelector('#printReport').disabled=true;
 document.querySelector('#printReport').textContent='Apply filters before printing';
});
filters.onsubmit=e=>{
 if(!filters.querySelector('[name=col]:checked')){e.preventDefault();alert('Select at least one column.')}
};
document.querySelector('#printReport').onclick=()=>window.print();
