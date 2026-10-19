package analytics

const mobileNavigationJS = `
const mobileNavigationMedia=window.matchMedia('(max-width:680px)');
function closeMobileMenu(){
 const wasOpen=byId('sidebar').classList.contains('menu-open');
 byId('sidebar').classList.remove('menu-open');
 byId('sidebar').removeAttribute('role');
 byId('sidebar').removeAttribute('aria-modal');
 byId('menuBackdrop').hidden=true;
 byId('menuToggle').setAttribute('aria-expanded','false');
 byId('menuToggle').setAttribute('aria-label','開啟功能選單');
 byId('mainContent').inert=false;
 document.querySelector('.mobile-bar').inert=false;
 document.body.classList.remove('menu-open-body');
 if(wasOpen&&mobileNavigationMedia.matches)byId('menuToggle').focus();
}
function openMobileMenu(){
 if(!mobileNavigationMedia.matches)return;
 byId('sidebar').classList.add('menu-open');
 byId('sidebar').setAttribute('role','dialog');
 byId('sidebar').setAttribute('aria-modal','true');
 byId('menuBackdrop').hidden=false;
 byId('menuToggle').setAttribute('aria-expanded','true');
 byId('menuToggle').setAttribute('aria-label','關閉功能選單');
 byId('mainContent').inert=true;
 document.querySelector('.mobile-bar').inert=true;
 document.body.classList.add('menu-open-body');
 byId('menuClose').focus();
}
byId('menuToggle').addEventListener('click',openMobileMenu);
byId('menuClose').addEventListener('click',closeMobileMenu);
byId('menuBackdrop').addEventListener('click',closeMobileMenu);
mobileNavigationMedia.addEventListener('change',closeMobileMenu);
document.addEventListener('keydown',event=>{
 if(!byId('sidebar').classList.contains('menu-open'))return;
 if(event.key==='Escape'){event.preventDefault();closeMobileMenu();return;}
 if(event.key!=='Tab')return;
 const buttons=[...byId('sidebar').querySelectorAll('button:not([disabled])')].filter(el=>el.getClientRects().length);
 const first=buttons[0],last=buttons[buttons.length-1];
 if(event.shiftKey&&document.activeElement===first){event.preventDefault();last.focus();}
 else if(!event.shiftKey&&document.activeElement===last){event.preventDefault();first.focus();}
});
`
