const cacheId='rq-shell-1';
self.addEventListener('install',event=>event.waitUntil(caches.open(cacheId).then(c=>c.addAll(['/offline.html','/site/rq192.png'])).then(()=>self.skipWaiting())));
self.addEventListener('activate',event=>event.waitUntil(self.clients.claim()));
self.addEventListener('fetch',event=>{
 const r=event.request,url=new URL(r.url);
 if(r.method!=='GET'||url.origin!==location.origin)return;
 if(r.mode==='navigate'&&['/','/index.html','/matches/','/account.html','/app/','/meta.html'].includes(url.pathname)){
  event.respondWith(fetch(r).catch(()=>caches.match('/offline.html')))
 }else if(url.pathname==='/site/rq192.png'){
  event.respondWith(caches.match('/site/rq192.png').then(hit=>hit||fetch(r)))
 }
});
