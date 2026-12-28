// The page in the browser. Everything it shows is already in the page; what is approved is the server's to decide.
{
// An issue card grows from its place in the list until it fills the whole panel, and shrinks back when closed.
function expander(p){
 const ls=p.querySelector('.ls');let ov,bx,card,run=[],opening;
 const state=c=>p.className='c is '+c;
 const settle=()=>{run.forEach(a=>a.cancel());run=[];bx.remove();ls.inert=opening;card.style.visibility='';card.setAttribute('aria-expanded',opening);
  if(opening){state('open');ov.querySelector('.hd').focus({preventScroll:true})}else{state('');ov.remove();ov=null;card.focus({preventScroll:true})}};
 const toggle=()=>{
  opening=!opening;
  if(run.length)return run.forEach(a=>a.reverse());
  // Measure both ends. The words then move with transforms only, so no text reflows on the way.
  const parts=el=>['b','div span'].map(q=>el.querySelector('.hd '+q)),at=el=>{const o=p.getBoundingClientRect(),r=el.getBoundingClientRect();return{x:r.left-o.left-1,y:r.top-o.top-1,w:r.width,h:r.height}};
  ov.hidden=true;state('');const h0=p.offsetHeight,c=at(card),from=parts(card).map(at),link=card.querySelector('.go'),lk=at(link),top=p.getBoundingClientRect().top;
  ov.hidden=false;state('open');const h1=p.offsetHeight,w=p.clientWidth,els=parts(ov),to=els.map(at),k=parseFloat(getComputedStyle(parts(card)[0]).fontSize)/parseFloat(getComputedStyle(els[0]).fontSize);
  bx=document.createElement('div');bx.className='bx';bx.append(link.cloneNode(true));Object.assign(bx.firstChild.style,{right:c.x+c.w-lk.x-lk.w+'px',top:lk.y-c.y+'px'});ov.before(bx);state('move');card.style.visibility='hidden';
  const still=matchMedia('(prefers-reduced-motion:reduce)').matches,T=still?0:480,px=n=>n+'px';
  const go=(el,a,b,start=0,end=1)=>run.push(el.animate(opening?[a,b]:[b,a],{delay:T*start,duration:T*(end-start),easing:end-start<1?'ease-out':'cubic-bezier(.32,.72,0,1)',fill:'both'}));
  go(p,{height:px(h0)},{height:px(h1)});
  go(bx,{left:px(c.x),top:px(c.y),width:px(c.w),height:px(c.h),borderRadius:'16px'},{left:'-1px',top:'-1px',width:px(w+2),height:px(h1),borderRadius:'26px'});
  go(bx,{backgroundColor:'#f5f5f5'},{backgroundColor:'#fff'});
  els.forEach((el,n)=>go(el,{transform:`translate(${from[n].x-to[n].x}px,${from[n].y-to[n].y}px)`+(n?'':` scale(${k})`)},{transform:'translate(0,0)'+(n?'':' scale(1)')}));
  const x=ov.querySelector('.hd svg');
  // The list and the detail never show at the same time: one leaves before the other arrives.
  const d=ov.querySelector('.d');
  if(opening){go(ls,{opacity:1},{opacity:0},0,.2);go(bx.firstChild,{opacity:1},{opacity:0},0,.2);go(x,{opacity:0},{opacity:1},.2,.7);go(d,{opacity:0},{opacity:1},.2,.7)}else{go(d,{opacity:0},{opacity:1},0,.2);go(x,{opacity:0},{opacity:1},0,.2);go(bx.firstChild,{opacity:1},{opacity:0},.4,.9);go(ls,{opacity:1},{opacity:0},.4,.9)}
  if(top<0)scrollTo({top:scrollY+top-12,behavior:still?'auto':'smooth'});
  run[0].onfinish=settle;
 };
 ls.onclick=e=>{const t=e.target.closest('.i');if(!t||ov)return;card=t;opening=false;
  ov=document.createElement('div');ov.className='ov';ov.append(p.querySelectorAll('template')[t.dataset.n].content.cloneNode(true));
  p.append(ov);ov.querySelector('.hd').onclick=toggle;toggle()};
 p.onkeydown=e=>{if(e.key=='Escape'&&ov&&opening)toggle()};
}
expander(document.querySelector('.is'));

// Totals follow the ticks, and Approve waits for one. An offer of one item has no box to tick.
const form=document.querySelector('form'),boxes=[...form.querySelectorAll('input[type=checkbox]')],ok=form.querySelector('.ok');
const show=()=>{
 if(!boxes.length)return;
 const cents=boxes.reduce((sum,box)=>sum+(box.checked?Number(box.dataset.cents):0),0);
 form.querySelector('.t').lastElementChild.textContent='$'+(cents/100).toLocaleString('en-US',{minimumFractionDigits:2});
 const n=boxes.filter(box=>box.checked).length;
 ok.firstElementChild.textContent=n?`Approve ${n} item${n>1?'s':''}`:'Select an item to approve';
 boxes.forEach(box=>box.parentNode.classList.toggle('off',!box.checked));
 ok.disabled=!n;
};
form.addEventListener('change',show);
// From the press until the next page, the button says so. Coming back to this page puts it as it was.
const label=ok.firstElementChild,before=label.textContent;
form.addEventListener('submit',()=>{ok.disabled=true;ok.classList.add('busy');label.textContent='Approving'});
addEventListener('pageshow',()=>{ok.disabled=false;ok.classList.remove('busy');label.textContent=before;show()});
}
