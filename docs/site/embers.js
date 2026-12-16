(() => {
  const toggle = document.querySelector('#motionToggle');
  const reduced = matchMedia('(prefers-reduced-motion: reduce)');
  const mobile = matchMedia('(max-width: 720px)');
  const preference = 'roshiq-site-motion';
  let enabled = true;
  try { enabled = localStorage.getItem(preference) !== 'off'; } catch {}
  const observer = new IntersectionObserver(entries => {
    for (const {target,isIntersecting} of entries)
      target.firstChild.classList.toggle('active',isIntersecting);
  });
  function render() {
    observer.disconnect();
    document.querySelectorAll('.atmosphere').forEach(el => el.remove());
    toggle.setAttribute('aria-pressed',String(enabled));
    if (!enabled || reduced.matches || document.hidden) return;
    for (const section of document.querySelectorAll('.hero, .midfield, .final')) {
      const middle = section.classList.contains('midfield');
      const layer = document.createElement('div');
      layer.className = 'atmosphere';
      layer.setAttribute('aria-hidden','true');
      const field = layer.appendChild(document.createElement('div'));
      field.className = 'embers';
      const count = middle ? (mobile.matches ? 39 : 90) : (mobile.matches ? 17 : 37);
      for (let i=0;i<count;i++) {
        const r = Math.random;
        const x = i%3===0 ? r()*100 : (i%2 ? r()*17 : 100-r()*17);
        const power = (.4+r()*.55)*(x>17 && x<83 ? .55 : 1);
        const ember = field.appendChild(document.createElement('i'));
        ember.style.cssText = '--x:'+x+'%;--y:'+r()*112+'%;--size:'+(1+r()*1.85)+'px;--power:'+power+
          ';--speed:'+(6+r()*8)+'s;--phase:'+(-r()*16)+'s;--drift:'+(r()*82-32)+'px';
      }
      section.prepend(layer);
      observer.observe(layer);
    }
  }
  toggle.addEventListener('click',()=>{
    enabled = !enabled;
    try { localStorage.setItem(preference,enabled?'on':'off'); } catch {}
    render();
  });
  reduced.addEventListener('change',render);
  mobile.addEventListener('change',render);
  document.addEventListener('visibilitychange',render);
  render();
})();
