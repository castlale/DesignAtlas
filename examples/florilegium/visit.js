'use strict';
(() => {
 const $=id=>document.getElementById(id);
 const all=s=>Array.from(document.querySelectorAll(s));
 const programme=JSON.parse($('data').textContent);
 const layouts=['folio','poster','agenda'];
 const pictures=programme.plates;
 const slots=programme.days.flatMap((day,d)=>day.places.map(([time,place,left],i)=>({
    key:d+'-'+i,day:d,time,place,left,
    label:'4 月 '+(17+d)+' 日 '+day.weekday,short:'4. '+(17+d)
 })));
 let format='folio',day=0,selected=null,party=1,plate=0,ticket=false;
 let invoker=null;
 const dialogs={};
 function announce(text=''){$('status').textContent=text}
 function showDialog(id,source){
   if(invoker)return;
   invoker=source;
   if(id==='confirm')$('reserve').disabled=true;
   // Before Bootstrap finishes opening, focus can still be on the trigger.
   // Remember a dismissal during that interval and close as soon as hiding is allowed.
   const node=$(id);
   let dismiss=false;
   function onEarlyKey(e){
     if(e.key==='Escape'){e.preventDefault();dismiss=true}
   }
   function onEarlyClick(e){
     if(e.target.closest('[data-bs-dismiss="modal"]'))dismiss=true;
   }
   document.addEventListener('keydown',onEarlyKey,true);
   node.addEventListener('click',onEarlyClick,true);
   node.addEventListener('shown.bs.modal',()=>{
     document.removeEventListener('keydown',onEarlyKey,true);
     node.removeEventListener('click',onEarlyClick,true);
     if(dismiss)dialogs[id].hide();
     else if(id==='confirm')$('reserve').disabled=false;
   },{once:true});
   dialogs[id].show(source);
 }
 function visit(node){
   node.scrollIntoView({block:'start'});
   node.focus({preventScroll:true});
 }
 $('skip-times').onclick=()=>visit($('times'));
 $('jump').onclick=()=>visit(format==='agenda'?$('open-art'):$('times'));
 for(const node of all('.modal')){
   dialogs[node.id]=new bootstrap.Modal(node);
   node.addEventListener('hidden.bs.modal',()=>{
     const source=invoker;invoker=null;
     if(node.id==='confirm'&&ticket)$('receipt').focus();
     else if(source&&source.isConnected)source.focus({preventScroll:true});
   });
   node.addEventListener('keydown',e=>{
     if(e.key!=='Tab')return;
     const options=Array.from(node.querySelectorAll('button,[href],[tabindex="0"],summary')).filter(b=>!b.disabled&&b.getClientRects().length);
     const first=options[0],last=options.at(-1);
     if(!first)return;
     if(e.shiftKey&&(e.target===node||e.target===first)){e.preventDefault();last.focus()}
     else if(!e.shiftKey&&e.target===last){e.preventDefault();first.focus()}
   });
 }
 function setPlate(index){
   plate=(index+pictures.length)%pictures.length;
   const work=pictures[plate];
   const number=String(plate+1).padStart(2,'0');
   $('plate-count').textContent=number+' / 03';
   $('plate-name').textContent=work.label;
   $('intro').textContent=programme.copy[work.accession];
   $('plate-year').textContent=work.date;
   $('plate-meta').textContent=work.short+' · '+work.date;
   $('picture-title').textContent=work.label+'　'+number+' / 03';
   $('credit').textContent=work.short+'　·　CMA '+work.accession;
   for(const img of [$('hero'),$('large')]){
     img.alt=work.alt;img.src=work.src;
   }
   $('open-art').setAttribute('aria-label','查看全幅图版，'+work.label);
   $('art').dataset.page=plate;
 }
 all('.prev').forEach(b=>b.onclick=()=>setPlate(plate-1));
 all('.next').forEach(b=>b.onclick=()=>setPlate(plate+1));
 $('open-art').onclick=()=>showDialog('image-dialog',$('open-art'));
 $('image-dialog').onkeydown=e=>{
   if(e.key==='ArrowLeft'||e.key==='ArrowRight'){
     e.preventDefault();setPlate(plate+(e.key==='ArrowLeft'?-1:1));
   }
 };
 $('rights').onclick=()=>showDialog('about',$('rights'));
 function updateAction(){
   $('jump').textContent=(format==='agenda')?'看图版 ↓':ticket?'看预约 ↓':'选场次 ↓';
   $('book').disabled=!selected;
   $('choice').textContent=selected?selected.label+'　'+selected.time+'　·　'+party+' 人':'请选择可预约的场次';
   $('complete').hidden=!ticket;
   $('times').classList.toggle('reserved',ticket);
   if(ticket)$('receipt').textContent=selected.label+'　'+selected.time+'　·　'+selected.place+'　·　'+party+' 人';
 }
 function updateRows(){
   const table=format==='agenda';
   $('rows').replaceChildren();
   all('[data-day]').forEach(button=>button.setAttribute('aria-pressed',String(+button.dataset.day===day)));
   const days=table?[0,1]:[day];
   let available=0;
   for(const which of days){
     const group=document.createElement('div');group.className='day-block';
     if(table){
       const label=document.createElement('h3');
       label.textContent='4 月 '+(17+which)+' 日　'+programme.days[which].weekday;
       group.append(label);
     }
     for(const slot of slots.filter(s=>s.day===which)){
       const holder=document.createElement('div');holder.className='holder';
       const input=document.createElement('input');
       input.type='radio';input.name='slot';input.value=slot.key;input.className='btn-check';
       input.id='slot-'+slot.key;input.autocomplete='off';
       input.checked=selected===slot;
       input.disabled=slot.left<party||ticket;
       if(!input.disabled)available++;
       const label=document.createElement('label');
       label.className='slot';label.htmlFor=input.id;
       const state=slot.left===0?'已满':slot.left<party?'余 '+slot.left+' 位，不足 '+party+' 人':'余 '+slot.left+' 位';
       holder.dataset.state=slot.left===0?'full':slot.left<party?'short':'open';
       const title=[slot.label,slot.time,slot.place,state].join('，');
       input.setAttribute('aria-label',title);
       for(const [c,t] of [['time',slot.time],['place',slot.place],['left',state],['indicator','']]){
         const el=document.createElement('span');
         el.className=c;
         el.textContent=c==='left'?t.replace('，','\n'):t;
         label.appendChild(el);
       }
       input.onchange=()=>{
         if(input.checked&&!input.disabled){
           selected=slot;day=slot.day;announce();updateAction();
         }
       };
       holder.append(input,label);group.append(holder);
     }
     $('rows').append(group);
   }
   $('day-summary').textContent=table||ticket?'':slots.find(s=>s.day===day).label+'　·　'+available+' 场可约';
   if(!available&&!ticket)announce(table?'这两天都没有足够余位，请减少人数。':'当天没有足够余位，换一天或减少人数。');
   updateAction();
 }
 all('[data-day]').forEach(b=>b.onclick=()=>{
   if(ticket||+b.dataset.day===day)return;
   const had=!!selected;
   selected=null;day=+b.dataset.day;
   announce(had?'已切换日期，请重新选择导览时间。':'');
   updateRows();
 });
 $('people').onchange=e=>{
   if(ticket)return;
   party=Number(e.target.value);
   if(selected&&selected.left<party){
     announce(selected.label+' '+selected.time+' 仅余 '+selected.left+' 位，请重选。');
     selected=null;
   }else announce();
   updateRows();
 };
 function endTime(time){
   const [h,m]=time.split(':').map(Number),total=h*60+m+programme.duration;
   return String(Math.floor(total/60)).padStart(2,'0')+':'+String(total%60).padStart(2,'0');
 }
 $('book').onclick=()=>{
   if(!selected||selected.left<party||ticket)return;
   $('summary').replaceChildren();
   for(const [term,value] of [['日期','2027 年 '+selected.label],['时间',selected.time+' – '+endTime(selected.time)],['集合点',selected.place],['人数',party+' 人 · 免费']]){
     const dt=document.createElement('dt'),dd=document.createElement('dd');
     dt.textContent=term;dd.textContent=value;
     $('summary').append(dt,dd);
   }
   showDialog('confirm',$('book'));
 };
 $('reserve').onclick=()=>{
   if(!selected||selected.left<party||ticket)return;
   ticket=true;announce();updateAction();dialogs.confirm.hide();
 };
 $('again').onclick=()=>{
   ticket=false;selected=null;announce();updateRows();
   const next=$('rows').querySelector('input:enabled[value^="'+day+'-"]')||$('rows').querySelector('input:enabled');
   (next||$('people')).focus();
 };
 function choose(value,remember=false){
   format=layouts.includes(value)?value:'folio';
   document.documentElement.dataset.format=format;
   const table=format==='agenda';
   $('exhibition').append(table?$('illustrations'):$('times'));
   all('[data-layout]').forEach(b=>b.setAttribute('aria-pressed',String(b.dataset.layout===format)));
   announce();updateRows();
   if(remember&&location.protocol==='file:'&&document.documentElement.dataset.host!=='reader'){
     try {history.replaceState(null,'','#'+format)} catch {}
   }
 }
 all('[data-layout]').forEach(b=>b.onclick=()=>choose(b.dataset.layout,true));
 window.addEventListener('hashchange',()=>{if(layouts.includes(location.hash.slice(1)))choose(location.hash.slice(1))});
 setPlate(0);choose(location.hash.slice(1));
 document.documentElement.dataset.ready='yes';
})();
