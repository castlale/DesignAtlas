// Run with Node.js, Playwright and Chrome. The generated ICO is checked in with the SVG masters.
const fs = require('node:fs');
const path = require('node:path');
const { chromium } = require(process.argv[2] || 'playwright');

async function build() {
  const browser = await chromium.launch({channel:'chrome', headless:true, timeout:10000});
  try {
    const page = await browser.newPage({offline:true});
    const svg = name => fs.readFileSync(path.join(__dirname, name+'.svg'),'utf8');
    const sizes = [256,128,96,80,72,64,60,56,48,40,36,32,28,24,20,16];
    const data = await page.evaluate(async ({full, small, sizes}) => {
      const frames = [];
      for (const n of sizes) {
        const img = new Image();
        const source = n<28 ? small : full;
        img.src = 'data:image/svg+xml;charset=utf-8,'+encodeURIComponent(
          source.replace(/width="\d+" height="\d+"/,'width="1024" height="1024"'));
        await img.decode();
        const canvas = document.createElement('canvas');
        canvas.width = canvas.height = n;
        const ctx = canvas.getContext('2d');
        ctx.imageSmoothingEnabled=true;
        ctx.imageSmoothingQuality='high';
        ctx.drawImage(img,0,0,n,n);
        frames.push(canvas.toDataURL().split(',')[1]);
      }
      return frames;
    },{full:svg('DesignAtlas'),small:svg('DesignAtlas-small'),sizes});
    const frames=data.map(s=>Buffer.from(s,'base64'));
    const header=Buffer.alloc(6+16*sizes.length);
    header.writeUInt16LE(1,2);
    header.writeUInt16LE(sizes.length,4);
    let offset=header.length;
    frames.forEach((png,i)=>{
      const k=6+16*i;
      header[k]=header[k+1]=sizes[i]%256;
      header.writeUInt16LE(1,k+4);
      header.writeUInt16LE(32,k+6);
      header.writeUInt32LE(png.length,k+8);
      header.writeUInt32LE(offset,k+12);
      offset+=png.length;
    });
    fs.writeFileSync(path.join(__dirname,'DesignAtlas.ico'),Buffer.concat([header,...frames]));
    if(process.argv[3]) {
      const dest=process.argv[3];
      fs.mkdirSync(dest,{recursive:true});
      fs.writeFileSync(path.join(dest,'DesignAtlas.png'),frames[0]);
      const row=[128,64,48,32,24,20,16].map(n=>
        '<img alt="'+n+'" src="data:image/png;base64,'+data[sizes.indexOf(n)]+'">').join('');
      await page.setViewportSize({width:520,height:312});
      await page.setContent('<style>body{margin:0}main{height:156px;display:flex;align-items:center;justify-content:space-evenly;background:#f6f3ec}main+main{background:#202224}</style><main>'+row+'</main><main>'+row+'</main>');
      await page.screenshot({path:path.join(dest,'sizes.png'),timeout:5000});
    }
  } finally { await browser.close(); }
}
build().catch(e=>{console.error(e);process.exitCode=1;});
