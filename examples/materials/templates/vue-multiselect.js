function mountSelector(){
 const {createApp,h,ref}=Vue;
 const items=['花期之外','黄花与鳞茎','图版里的秘密','手工上色','叶脉观察','四月的花园'];
 createApp({setup(){
   const value=ref([]);
   return ()=>h('div',[
      h('label',{for:'topics'},'选择感兴趣的主题，最多两项'),
      h(VueformMultiselect,{
         id:'topics',mode:'tags',max:2,options:items,searchable:true,
         placeholder:'输入主题关键词',noResultsText:'没有对应主题',noOptionsText:'没有可选主题',
         closeOnSelect:true,modelValue:value.value,
         'onUpdate:modelValue':v=>{value.value=v||[]}
      }),
      h('output',{'aria-live':'polite',id:'picked'},value.value.length
         ?'已选 '+value.value.length+' / 2　'+value.value.join('、'):'尚未选择'),
      h('div',{style:'margin-top:14px'},[h('button',{type:'button',id:'clear',onClick:()=>{value.value=[]}},'清空选择')])
   ])
 }}).mount('#vueApp')
}
mountSelector();
snippet('<!-- 依次引入 Vue 运行时、Vueform Multiselect 与默认主题。路径相对于离线包根目录。 -->\n'+
 '<link rel="stylesheet" href="vendor/vueform-multiselect/default.css">\n'+
 '<script src="vendor/vue/vue.runtime.global.prod.js"><'+'/script>\n'+
 '<script src="vendor/vueform-multiselect/multiselect.global.js"><'+'/script>\n'+
 '<div id="vueApp"></div>\n<script>\n('+mountSelector.toString()+')();\n<'+'/script>');
