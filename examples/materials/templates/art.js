const img=$('picture');
$('meta').textContent=spec.title+' · '+spec.date;
$('detail').onclick=()=>{
 const detail=$('plate').classList.toggle('detail');
 $('detail').setAttribute('aria-pressed',String(detail));
 $('detail').textContent=detail?'查看全幅':'观察局部';
 $('picture').style.objectPosition=detail?spec.position:'center';
};
snippet('<!-- The Cleveland Museum of Art · '+spec.number+' · CC0 · '+spec.url+' -->\n'+img.outerHTML);
