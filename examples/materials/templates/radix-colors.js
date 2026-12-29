let level=12;
const swatches=[];
function luminance(hex){
 const [r,g,b]=hex.slice(1).match(/../g).map(t=>parseInt(t,16)/255)
  .map(c=>c<=.04045?c/12.92:Math.pow((c+.055)/1.055,2.4));
 return .2126*r+.7152*g+.0722*b;
}
function ratio(a,b){
 const aa=luminance(a),bb=luminance(b);
 return (Math.max(aa,bb)+.05)/(Math.min(aa,bb)+.05);
}
for(let j=1;j<=12;j++){
 const b=make('button',j);b.type='button';
 b.onclick=()=>{level=j;paint()};
 $('swatches').append(b);swatches.push(b);
}
fillOptions($('family'),Object.keys(spec.scales).map((c,i)=>[c,spec.hues[i]+' · '+c]));
$('family').value='jade';
function paint(){
 const scale=$('family').value,mode=$('dark').checked?'dark':'light',colors=spec.scales[scale][mode];
 swatches.forEach((el,i)=>{
   el.style.backgroundColor=colors[i];
   el.style.color=luminance(colors[i])>.18?'#000':'#fff';
   el.title=scale+'-'+(i+1)+' '+colors[i];
   el.setAttribute('aria-label',el.title);
   el.setAttribute('aria-pressed',String(level===i+1));
 });
 const ink=colors[level-1],paper=colors[0],score=ratio(ink,paper);
 $('inktest').style.color=ink;$('inktest').style.backgroundColor=paper;
 $('value').textContent=scale+'-'+level+' '+ink.toUpperCase()+' / '+paper.toUpperCase();
 $('ratio').textContent=score.toFixed(2)+' : 1　'+(score>=4.5?'达到常规文字 4.5:1':'低于常规文字 4.5:1');
 const lines=colors.map((value,i)=>`  --${scale}-${i+1}: ${value};`);
 snippet(`:root {\n${lines.join('\n')}\n}\n.title { color: var(--${scale}-${level}); background: var(--${scale}-1); }\n/*\n${$('credits').textContent}\n*/`);
}
listen('family',paint);listen('dark',paint);paint();
