(()=>{
const c=document.getElementById('sky'),Z=window.ZAH={};
Z.toast=(m,k)=>{let b=document.getElementById('toasts');if(!b){b=document.createElement('div');b.id='toasts';document.body.append(b)}const e=document.createElement('div');e.className='toast '+(k||'');e.textContent=m;b.append(e);setTimeout(()=>{e.classList.add('out');setTimeout(()=>e.remove(),300)},3400)};
if(!c)return;
const x=c.getContext('2d'),rm=matchMedia('(prefers-reduced-motion:reduce)').matches;
let W,H,S,mx=0,my=0,lx=0,ly=0,wp=0,met=null,nm=3000;
const cl=[['70,84,170',.16,.22,.25],['170,120,60',.12,.85,.4],['96,60,150',.12,.5,1]];
Z.warp=()=>{wp=1.2};
function rs(){W=c.width=innerWidth;H=c.height=innerHeight;S=Array.from({length:W<700?80:150},(_,i)=>({x:Math.random()*W,y:Math.random()*H,l:i%3,r:.5+(i%3)*.5,p:Math.random()*6,v:.4+Math.random()}))}
addEventListener('resize',rs);addEventListener('pointermove',e=>{mx=e.clientX/W-.5;my=e.clientY/H-.5});
function frame(t){
x.clearRect(0,0,W,H);lx+=(mx-lx)*.05;ly+=(my-ly)*.05;
for(const[rgb,a,fx,fy]of cl){const R=Math.max(W,H)*.55,cx=W*fx-lx*30,cy=H*fy-ly*30,g=x.createRadialGradient(cx,cy,0,cx,cy,R);g.addColorStop(0,`rgba(${rgb},${a})`);g.addColorStop(1,`rgba(${rgb},0)`);x.fillStyle=g;x.fillRect(0,0,W,H)}
const near=[];
for(const s of S){const d=(s.l+1)*10,px=((s.x-lx*d)%W+W)%W,py=((s.y-ly*d)%H+H)%H,a=(.35+.65*(.5+.5*Math.sin(t/900*s.v+s.p)))*(.4+s.l*.3);
if(wp>.01){const dx=px-W/2,dy=py-H/2;x.strokeStyle=`rgba(244,236,214,${a})`;x.lineWidth=s.r;x.beginPath();x.moveTo(px,py);x.lineTo(px+dx*wp*.9,py+dy*wp*.9);x.stroke()}
else{x.fillStyle=`rgba(244,236,214,${a})`;x.beginPath();x.arc(px,py,s.r,0,6.3);x.fill()}
if(s.l==2)near.push([px,py])}
x.lineWidth=1;
for(let i=0;i<near.length;i++)for(let j=i+1;j<near.length;j++){const d=Math.hypot(near[i][0]-near[j][0],near[i][1]-near[j][1]);if(d<140){x.strokeStyle=`rgba(201,170,113,${(1-d/140)*.3})`;x.beginPath();x.moveTo(...near[i]);x.lineTo(...near[j]);x.stroke()}}
wp*=.94;
if(!met&&t>nm){met={x:Math.random()*W*.8,y:Math.random()*H*.4,t};nm=t+6000+Math.random()*6000}
if(met){const k=(t-met.t)/900;if(k>1)met=null;else{const px=met.x+k*340,py=met.y+k*170,g=x.createLinearGradient(px,py,px-120,py-60);g.addColorStop(0,`rgba(248,231,210,${1-k})`);g.addColorStop(1,'rgba(248,231,210,0)');x.strokeStyle=g;x.lineWidth=1.6;x.beginPath();x.moveTo(px,py);x.lineTo(px-120,py-60);x.stroke()}}
if(!rm)requestAnimationFrame(frame)}
rs();rm?frame(0):requestAnimationFrame(frame);
})();
