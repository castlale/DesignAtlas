function setup(note,trigger,delay,reduce,out){
 const media=matchMedia('(prefers-reduced-motion: reduce)');
 let open=false,playing=null,revision=0;
 const describe=()=>{out.textContent=delay.value+' ms';};
 const move=()=>{
   const current=++revision,target=open?1:0;
   const duration=(media.matches||reduce.checked)?0:Number(delay.value)/1000;
   playing?.stop();
   playing=null;
   const start=Number(getComputedStyle(note).opacity);
   // A stopped element animation can commit styles on the next frame. Own both values in one update.
   const paint=value=>{
     if(current!==revision)return;
     note.style.opacity=String(value);
     note.style.transform='translateY('+(14*(1-value))+'px)';
   };
   trigger.textContent=open?'收起图注':'展开图注';
   trigger.setAttribute('aria-expanded',String(open));
   note.setAttribute('aria-hidden',String(!open));
   note.inert=!open;
   if(duration===0||start===target){paint(target);return;}
   playing=Motion.animate(start,target,{duration,ease:[.2,.72,.18,1],onUpdate:paint,onComplete:()=>paint(target)});
 };
 trigger.onclick=()=>{open=!open;move()};
 delay.oninput=describe;
 reduce.onchange=move;
 media.addEventListener('change',move);
 describe();
}
setup($('caption'),$('toggle'),$('duration'),$('reduce'),$('durationout'));
function copyExample(){
 const node=$('demo').cloneNode(true);
 const note=node.querySelector('#caption');
 note.setAttribute('style','opacity:0;transform:translateY(14px)');
 note.setAttribute('aria-hidden','true');note.inert=true;
 const button=node.querySelector('#toggle');
 button.textContent='展开图注';button.setAttribute('aria-expanded','false');
 node.querySelector('#duration').setAttribute('value',$('duration').value);
 node.querySelector('#reduce').toggleAttribute('checked',$('reduce').checked);
 snippet('<!-- 先加载 vendor/motion/motion.js -->\n'+node.innerHTML+'\n<script>\n('+setup.toString()+")(...['caption','toggle','duration','reduce','durationout'].map(id=>document.getElementById(id)));\n<"+"/script>");
}
$('duration').addEventListener('input',copyExample);
$('reduce').addEventListener('change',copyExample);
copyExample();
