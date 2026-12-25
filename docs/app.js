(() => {
  'use strict';

  const REPO = 'Abdullaherain0131/AAE-Launcher';
  const REDUCED_MOTION = window.matchMedia('(prefers-reduced-motion: reduce)').matches;

  /* -----------------------------------------------------------
   * 1. Sticky Header Scroll State & Mobile Drawer
   * --------------------------------------------------------- */
  const header = document.getElementById('site-header');
  const menuToggle = document.getElementById('menu-toggle');
  const mobileDrawer = document.getElementById('mobile-drawer');

  function updateHeader() {
    if (!header) return;
    header.classList.toggle('is-scrolled', window.scrollY > 12);
  }
  window.addEventListener('scroll', updateHeader, { passive: true });
  updateHeader();

  if (menuToggle && mobileDrawer) {
    menuToggle.addEventListener('click', () => {
      const open = mobileDrawer.classList.toggle('is-open');
      menuToggle.setAttribute('aria-expanded', String(open));
    });
    mobileDrawer.querySelectorAll('a').forEach((link) => {
      link.addEventListener('click', () => {
        mobileDrawer.classList.remove('is-open');
        menuToggle.setAttribute('aria-expanded', 'false');
      });
    });
  }

  /* -----------------------------------------------------------
   * 2. Scroll-Triggered Staggered Reveals
   * --------------------------------------------------------- */
  const revealNodes = document.querySelectorAll('.reveal');
  if (REDUCED_MOTION || !('IntersectionObserver' in window)) {
    revealNodes.forEach((el) => el.classList.add('is-visible'));
  } else {
    const observer = new IntersectionObserver(
      (entries) => {
        entries.forEach((entry) => {
          if (entry.isIntersecting) {
            entry.target.classList.add('is-visible');
            observer.unobserve(entry.target);
          }
        });
      },
      { threshold: 0.08, rootMargin: '0px 0px -32px 0px' }
    );
    revealNodes.forEach((el) => observer.observe(el));

    const revealInView = () => {
      revealNodes.forEach((el) => {
        if (el.classList.contains('is-visible')) return;
        const rect = el.getBoundingClientRect();
        if (rect.top < window.innerHeight * 1.05 && rect.bottom > -40) {
          el.classList.add('is-visible');
          observer.unobserve(el);
        }
      });
    };

    requestAnimationFrame(revealInView);
    window.addEventListener('hashchange', () => setTimeout(revealInView, 60));
    window.addEventListener('load', revealInView);
  }

  /* -----------------------------------------------------------
   * 3. Interactive 3D Perspective Tilt on Launcher Preview
   * --------------------------------------------------------- */
  const stage = document.getElementById('preview-stage');
  const frame = document.getElementById('preview-frame');
  const sheen = document.getElementById('preview-sheen');

  if (stage && frame && !REDUCED_MOTION) {
    let targetRx = 0;
    let targetRy = 0;
    let curRx = 0;
    let curRy = 0;
    let rafTilt = null;

    function animateTilt() {
      curRx += (targetRx - curRx) * 0.12;
      curRy += (targetRy - curRy) * 0.12;
      frame.style.transform = `rotateX(${curRx.toFixed(3)}deg) rotateY(${curRy.toFixed(3)}deg)`;

      if (Math.abs(targetRx - curRx) > 0.02 || Math.abs(targetRy - curRy) > 0.02) {
        rafTilt = requestAnimationFrame(animateTilt);
      } else {
        rafTilt = null;
      }
    }

    stage.addEventListener('pointermove', (e) => {
      const rect = stage.getBoundingClientRect();
      const px = (e.clientX - rect.left) / rect.width;
      const py = (e.clientY - rect.top) / rect.height;
      targetRy = (px - 0.5) * 9;
      targetRx = (0.5 - py) * 7;

      if (sheen) {
        sheen.style.setProperty('--sx', `${(px * 100).toFixed(1)}%`);
        sheen.style.setProperty('--sy', `${(py * 100).toFixed(1)}%`);
      }
      if (!rafTilt) rafTilt = requestAnimationFrame(animateTilt);
    });

    stage.addEventListener('pointerleave', () => {
      targetRx = 0;
      targetRy = 0;
      if (!rafTilt) rafTilt = requestAnimationFrame(animateTilt);
    });
  }

  /* -----------------------------------------------------------
   * 4. Bento Card Cursor Spotlight
   * --------------------------------------------------------- */
  const bentoCards = document.querySelectorAll('.bento-card');
  if (!REDUCED_MOTION) {
    bentoCards.forEach((card) => {
      card.addEventListener('pointermove', (e) => {
        const rect = card.getBoundingClientRect();
        card.style.setProperty('--mx', `${e.clientX - rect.left}px`);
        card.style.setProperty('--my', `${e.clientY - rect.top}px`);
      });
    });
  }

  /* -----------------------------------------------------------
   * 5. Interactive FPS / Frame-Time Benchmark Slider
   * --------------------------------------------------------- */
  const fpsSlider = document.getElementById('fps-slider');
  const ratioEl = document.getElementById('bench-ratio');
  const aaeFpsKpi = document.getElementById('kpi-aae-fps');
  const aaeMsKpi = document.getElementById('kpi-aae-ms');
  const stdFpsKpi = document.getElementById('kpi-std-fps');
  const stdMsKpi = document.getElementById('kpi-std-ms');
  const aaeBar = document.getElementById('bar-aae');
  const stdBar = document.getElementById('bar-std');
  const aaeReadout = document.getElementById('readout-aae-fps');
  const aaeMsReadout = document.getElementById('readout-aae-ms');
  const stdReadout = document.getElementById('readout-std-fps');
  const stdMsReadout = document.getElementById('readout-std-ms');

  function updateBenchmark(stdFpsRaw) {
    const MAX_SCALE = 520;
    const stdFps = Math.max(30, Math.min(180, Number(stdFpsRaw) || 90));
    if (fpsSlider && Number(fpsSlider.value) !== stdFps) {
      fpsSlider.value = String(stdFps);
    }
    // Realistic nonlinear scaling curve for native Rust/Vulkan vs JVM overhead
    const multiplier = 4.45 - ((stdFps - 30) / 150) * 0.45;
    const aaeFps = Math.round(stdFps * multiplier);
    const stdMs = (1000 / stdFps).toFixed(1);
    const aaeMs = (1000 / aaeFps).toFixed(1);
    const ratioStr = (aaeFps / stdFps).toFixed(1).replace('.', ',');

    const aaePct = Math.min(100, (aaeFps / MAX_SCALE) * 100);
    const stdPct = (stdFps / MAX_SCALE) * 100;

    if (ratioEl) ratioEl.textContent = `${ratioStr}\u00D7`;
    if (aaeFpsKpi) aaeFpsKpi.textContent = String(aaeFps);
    if (aaeMsKpi) aaeMsKpi.textContent = `${aaeMs} ms kare s\u00FCresi`;
    if (stdFpsKpi) stdFpsKpi.textContent = String(stdFps);
    if (stdMsKpi) stdMsKpi.textContent = `${stdMs} ms kare s\u00FCresi`;

    if (aaeReadout) aaeReadout.textContent = `${aaeFps} FPS`;
    if (aaeMsReadout) aaeMsReadout.textContent = `${aaeMs} ms`;
    if (stdReadout) stdReadout.textContent = `${stdFps} FPS`;
    if (stdMsReadout) stdMsReadout.textContent = `${stdMs} ms`;

    if (aaeBar) aaeBar.style.setProperty('--fill', `${aaePct.toFixed(1)}%`);
    if (stdBar) stdBar.style.setProperty('--fill', `${stdPct.toFixed(1)}%`);
  }

  if (fpsSlider) {
    fpsSlider.addEventListener('input', (e) => updateBenchmark(e.target.value));
    updateBenchmark(fpsSlider.value);
  }

  /* -----------------------------------------------------------
   * 6. Subtle Ambient Starfield / Mesh Canvas
   * --------------------------------------------------------- */
  const canvas = document.getElementById('ambient-canvas');
  if (canvas && !REDUCED_MOTION) {
    const ctx = canvas.getContext('2d');
    if (ctx) {
      let width = 0;
      let height = 0;
      let particles = [];
      let pointerX = 0.5;
      let pointerY = 0.35;
      let rafId = null;

      function resize() {
        const dpr = Math.min(window.devicePixelRatio || 1, 2);
        width = window.innerWidth;
        height = window.innerHeight;
        canvas.width = Math.floor(width * dpr);
        canvas.height = Math.floor(height * dpr);
        ctx.setTransform(dpr, 0, 0, dpr, 0, 0);

        const count = Math.min(54, Math.max(24, Math.floor((width * height) / 36000)));
        particles = Array.from({ length: count }, (_, i) => ({
          x: Math.random() * width,
          y: Math.random() * height,
          r: 0.7 + Math.random() * 1.35,
          vx: (Math.random() - 0.5) * 0.14,
          vy: (Math.random() - 0.5) * 0.14,
          alpha: 0.12 + Math.random() * 0.3,
          hue: i % 3 === 0 ? '34, 211, 238' : i % 3 === 1 ? '167, 139, 250' : '226, 232, 240'
        }));
      }

      window.addEventListener('resize', resize, { passive: true });
      window.addEventListener(
        'pointermove',
        (e) => {
          pointerX = e.clientX / Math.max(1, width);
          pointerY = e.clientY / Math.max(1, height);
        },
        { passive: true }
      );

      function render() {
        if (document.hidden) {
          rafId = requestAnimationFrame(render);
          return;
        }
        ctx.clearRect(0, 0, width, height);

        const shiftX = (pointerX - 0.5) * 16;
        const shiftY = (pointerY - 0.5) * 12;

        for (let i = 0; i < particles.length; i++) {
          const p = particles[i];
          p.x += p.vx;
          p.y += p.vy;
          if (p.x < -10) p.x = width + 10;
          if (p.x > width + 10) p.x = -10;
          if (p.y < -10) p.y = height + 10;
          if (p.y > height + 10) p.y = -10;

          ctx.beginPath();
          ctx.arc(p.x + shiftX * (p.r * 0.4), p.y + shiftY * (p.r * 0.4), p.r, 0, Math.PI * 2);
          ctx.fillStyle = `rgba(${p.hue}, ${p.alpha})`;
          ctx.fill();
        }

        rafId = requestAnimationFrame(render);
      }

      resize();
      rafId = requestAnimationFrame(render);
      window.addEventListener('beforeunload', () => {
        if (rafId) cancelAnimationFrame(rafId);
      });
    }
  }

  /* -----------------------------------------------------------
   * 7. Live GitHub Releases API Integration & SHA-256 Copy
   * --------------------------------------------------------- */
  let shaCopyPayload = '';

  function formatBytes(bytes) {
    if (!bytes || Number.isNaN(bytes)) return '';
    if (bytes >= 1024 * 1024) return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
    return `${Math.round(bytes / 1024)} KB`;
  }

  function formatDateTR(iso) {
    if (!iso) return '';
    try {
      return new Intl.DateTimeFormat('tr-TR', {
        day: 'numeric',
        month: 'long',
        year: 'numeric'
      }).format(new Date(iso));
    } catch {
      return iso.slice(0, 10);
    }
  }

  async function loadLatestRelease() {
    try {
      const res = await fetch(`https://api.github.com/repos/${REPO}/releases/latest`, {
        headers: { Accept: 'application/vnd.github+json' }
      });
      if (!res.ok) return;
      const release = await res.json();
      const tag = release.tag_name || 'v6.0.0';
      const releaseUrl = release.html_url || `https://github.com/${REPO}/releases/latest`;
      const dateStr = formatDateTR(release.published_at);
      const assets = Array.isArray(release.assets) ? release.assets : [];

      const exeAsset = assets.find((a) => /^AAE-Launcher\.exe$/i.test(a.name));
      const setupAsset = assets.find((a) => /Setup.*\.exe$/i.test(a.name));
      const shaAsset = assets.find((a) => /SHA256SUMS\.txt$/i.test(a.name));

      const primaryAsset = setupAsset || exeAsset;

      const setText = (id, value) => {
        const el = document.getElementById(id);
        if (el && value) el.textContent = value;
      };

      setText('nav-ver', tag);
      setText('hero-ver-text', `S\u00FCr\u00FCm ${tag} yay\u0131nda`);
      setText('dl-ver-badge', tag);
      if (dateStr) setText('dl-date-badge', dateStr);

      const heroPill = document.getElementById('hero-release-pill');
      if (heroPill) heroPill.href = releaseUrl;

      const heroBtn = document.getElementById('hero-download-btn');
      const heroMeta = document.getElementById('hero-download-meta');
      if (primaryAsset && heroBtn) {
        heroBtn.href = primaryAsset.browser_download_url;
        if (heroMeta) heroMeta.textContent = formatBytes(primaryAsset.size);
      }

      const primaryCardTitle = document.getElementById('primary-dl-title');
      const primaryCardDesc = document.getElementById('primary-dl-desc');
      const primaryCardSize = document.getElementById('primary-dl-size');
      const primaryCardBtn = document.getElementById('primary-dl-btn');
      const primaryCardBtnLabel = document.getElementById('primary-dl-btn-label');

      if (setupAsset) {
        if (primaryCardTitle) primaryCardTitle.textContent = 'Tam Kurulum Paketi';
        if (primaryCardDesc) {
          primaryCardDesc.textContent =
            'AAE Launcher, Rust Vulkan 26.3 motoru ve k\u0131sayollar tek kurulum sihirbaz\u0131nda.';
        }
        if (primaryCardSize) primaryCardSize.textContent = formatBytes(setupAsset.size);
        if (primaryCardBtn) primaryCardBtn.href = setupAsset.browser_download_url;
        if (primaryCardBtnLabel) primaryCardBtnLabel.textContent = `${setupAsset.name} \u0130ndir`;
      } else if (exeAsset) {
        if (primaryCardTitle) primaryCardTitle.textContent = 'Windows Ba\u015Flat\u0131c\u0131';
        if (primaryCardDesc) {
          primaryCardDesc.textContent =
            'Kurulum gerektirmeyen tek dosya ba\u015Flat\u0131c\u0131. Oyun motoru, Java \u00E7al\u0131\u015Fma zamanlar\u0131 ve g\u00FCncellemeler uygulama i\u00E7inden y\u00F6netilir.';
        }
        if (primaryCardSize) primaryCardSize.textContent = formatBytes(exeAsset.size);
        if (primaryCardBtn) primaryCardBtn.href = exeAsset.browser_download_url;
        if (primaryCardBtnLabel) primaryCardBtnLabel.textContent = `${exeAsset.name} \u0130ndir`;
      }

      // Secondary card asset list
      const secondaryBtn = document.getElementById('secondary-dl-btn');
      const secondaryBtnLabel = document.getElementById('secondary-dl-btn-label');
      if (setupAsset && exeAsset && secondaryBtn) {
        secondaryBtn.href = exeAsset.browser_download_url;
        if (secondaryBtnLabel) secondaryBtnLabel.textContent = `${exeAsset.name} (${formatBytes(exeAsset.size)})`;
      } else if (secondaryBtn) {
        secondaryBtn.href = releaseUrl;
      }

      const fileList = document.getElementById('release-file-list');
      if (fileList && assets.length > 0) {
        fileList.innerHTML = '';
        assets.slice(0, 4).forEach((asset) => {
          const li = document.createElement('li');
          const a = document.createElement('a');
          a.href = asset.browser_download_url;
          a.textContent = asset.name;
          const sz = document.createElement('span');
          sz.textContent = formatBytes(asset.size);
          li.append(a, sz);
          fileList.appendChild(li);
        });
      }

      // Changelog link & summary
      const changelogLink = document.getElementById('changelog-link');
      if (changelogLink) changelogLink.href = releaseUrl;

      const changelogSummary = document.getElementById('changelog-summary');
      if (changelogSummary) {
        const cleanBody = (release.body || '')
          .replace(/\*\*/g, '')
          .replace(/https?:\/\/\S+/g, '')
          .replace(/^Full Changelog\s*:?\s*/i, '')
          .trim();
        if (cleanBody.length > 18 && cleanBody.length < 180) {
          changelogSummary.textContent = cleanBody;
        } else {
          changelogSummary.textContent = `${tag} derlemesi GitHub Actions \u00FCzerinden kaynak koddan otomatik \u00FCretildi.`;
        }
      }

      // SHA-256 verification link & raw value
      const shaLink = document.getElementById('sha-file-link');
      const shaVal = document.getElementById('sha-value');
      if (shaAsset) {
        if (shaLink) shaLink.href = shaAsset.browser_download_url;
        shaCopyPayload = shaAsset.browser_download_url;
        if (shaVal) shaVal.textContent = `SHA256SUMS.txt (${tag}) \u00B7 GitHub Releases do\u011Frulama dosyas\u0131 haz\u0131r`;

        // Try reading manifest.json from raw main branch for direct hash display (CORS-friendly)
        try {
          const mRes = await fetch(`https://raw.githubusercontent.com/${REPO}/main/manifest.json`);
          if (mRes.ok) {
            const manifest = await mRes.json();
            const hash = manifest.sha256 || manifest.launcher_sha256 || (manifest.files && manifest.files['AAE-Launcher.exe']);
            if (typeof hash === 'string' && hash.length >= 32) {
              shaCopyPayload = hash;
              if (shaVal) shaVal.textContent = hash;
            }
          }
        } catch {
          // Keep release SHA256SUMS link fallback
        }
      }
    } catch {
      // Graceful offline fallback already rendered in HTML
    }
  }

  const copyShaBtn = document.getElementById('copy-sha-btn');
  if (copyShaBtn) {
    copyShaBtn.addEventListener('click', async () => {
      const fallback = document.getElementById('sha-value')?.textContent || '';
      const payload = shaCopyPayload || fallback;
      try {
        await navigator.clipboard.writeText(payload);
        const orig = copyShaBtn.textContent;
        copyShaBtn.textContent = 'Kopyaland\u0131';
        setTimeout(() => {
          copyShaBtn.textContent = orig;
        }, 1800);
      } catch {
        // Ignore clipboard errors in non-secure file:// context
      }
    });
  }

  loadLatestRelease();
})();
