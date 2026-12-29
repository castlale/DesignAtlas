let chosen='book-open';
const buttons=[];
for(const [name,svg] of Object.entries(spec.icons)){
  const b=make('button','');
  b.type='button';b.title=name;b.setAttribute('aria-label',name);
  b.dataset.icon=name;
  b.onclick=()=>{chosen=name;draw()};
  $('glyphs').append(b);buttons.push(b);
}
function draw(){
  const width=Number($('stroke').value);
  const n=Number($('size').value);
  $('strokeout').textContent=width;
  $('iconout').textContent=n+' px';
  $('name').textContent=chosen;
  function adjusted(name,size){
    return spec.icons[name].replace('width="24"',`width="${size}"`).replace('height="24"',`height="${size}"`)
      .replace('stroke-width="2"',`stroke-width="${width}"`);
  }
  for(const button of buttons){
    const id=button.dataset.icon;
    button.innerHTML=adjusted(id,n);
    button.setAttribute('aria-pressed',String(id===chosen));
  }
  const svg=adjusted(chosen,n);
  $('chosen').innerHTML=svg;
  snippet('<!--\n'+$('credits').textContent+'\n-->\n'+svg);
}
listen('stroke',draw);listen('size',draw);
draw();
