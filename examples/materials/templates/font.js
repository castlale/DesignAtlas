const cjk=spec.key.startsWith('noto');
const italic=spec.key==='fraunces';
const presets=cjk?['花期之外','一朵花的时间','植物图谱中的百合','展览预约工作坊','月季与蔷薇','纸上春天']:
  ['In Bloom','Lilium · N° 07','April 17, 2027','10:30 / 14:00 / 16:45','1234567890'];
fillOptions($('phrase'),presets.map(value=>[value,value]));
$('rotated').parentElement.hidden=!cjk;
$('slanted').parentElement.hidden=!italic;
$('weight').min=spec.min;
$('weight').max=spec.max;
$('weight').value=spec.initial;
$('sample').style.fontFamily=$('testline').style.fontFamily='"'+spec.family+'",sans-serif';
$('smaller').textContent=cjk?'林野来信　春季开放日　四月十七日':'Florilegium / 014 · Redouté, 1802–16';
function redraw(){
 const size=Number($('fontsize').value);
 const weight=Number($('weight').value);
 const vertical=cjk&&$('rotated').checked;
 const style=italic&&$('slanted').checked?'italic':'normal';
 $('sizeout').textContent=size+'px';
 $('weightout').textContent=weight;
 $('sample').textContent=$('phrase').value;
 $('sample').classList.toggle('vertical',vertical);
 $('sample').style.fontSize=size+'px';
 $('testline').style.fontStyle=$('sample').style.fontStyle=style;
 $('testline').style.fontWeight=$('sample').style.fontWeight=weight;
 const faces=document.querySelector('#face').textContent;
 const mode=vertical?'writing-mode:vertical-rl;':'';
 const rule=`.specimen-title{font-family:"${spec.family}",sans-serif;font-style:${style};font-weight:${weight};font-size:${size}px;line-height:1.26;${mode}}`;
 const labels=$('phrase').value;
 const partial=cjk?'/* 此文件为 OFL 改名试样，仅含选定字形。完整字体见离线包。 */\n':'';
 snippet(partial+rule+'\n/* '+labels+' */\n'+faces+'\n/*\n'+$('credits').textContent+'\n*/');
}
for(const id of ['phrase','fontsize','weight','rotated','slanted'])listen(id,redraw);
redraw();
