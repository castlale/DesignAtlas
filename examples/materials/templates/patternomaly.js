const swatches=[];
let selected='diagonal';
for(const [key,title] of Object.entries(spec.names)){
 const b=make('button','');b.type='button';
 b.title=title;b.setAttribute('aria-label',title);
 b.dataset.pattern=key;
 const canvas=document.createElement('canvas');
 canvas.width=130;canvas.height=62;b.append(canvas);
 b.onclick=()=>{selected=key;draw()};
 $('patterns').append(b);swatches.push(b);
}
function draw(){
 const size=Number($('pitch').value),bg=$('paper').value,ink=$('ink').value;
 $('pitchout').textContent=size+' px';
 const fill=(canvas,key)=>{
   const ctx=canvas.getContext('2d');
   ctx.clearRect(0,0,canvas.width,canvas.height);
   ctx.fillStyle=pattern.draw(key,bg,ink,size);
   ctx.fillRect(0,0,canvas.width,canvas.height);
 };
 for(const b of swatches){
   b.setAttribute('aria-pressed',String(b.dataset.pattern===selected));
   fill(b.firstChild,b.dataset.pattern);
 }
 const strip=$('weave');strip.width=strip.clientWidth;strip.height=strip.clientHeight;
 fill(strip,selected);
 $('pattern-name').textContent=spec.names[selected]+' · '+selected;
 const tile=document.createElement('canvas');
 tile.width=tile.height=size*8;
 fill(tile,selected);
 snippet(`/* Patternomaly 1.3.2 · ${selected} */
.edging { background: ${bg} url(${tile.toDataURL()}) repeat; }
/*
${$('credits').textContent}
*/`);
}
for(const id of ['pitch','paper','ink'])listen(id,draw);
new ResizeObserver(draw).observe($('weave'));
draw();
