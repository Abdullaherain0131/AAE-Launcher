(() => {
  'use strict';

  const REPO = 'Abdullaherain0131/AAE-Launcher';
  const REDUCED_MOTION = false;
  const FALLBACK_URL = `https://github.com/${REPO}/releases/latest/download/AAE-Launcher.exe`;

  let downloadUrl = FALLBACK_URL;
  let fileName = 'AAE-Launcher.exe';
  let triggered = false;
  let countdownTimer = null;

  const progressBar = document.getElementById('scroll-progress');
  const orb1 = document.getElementById('orb-1');
  const orb2 = document.getElementById('orb-2');
  const orb3 = document.getElementById('orb-3');
  const ambientCanvas = document.getElementById('ambient-canvas');

  const countdownBox = document.getElementById('countdown-box');
  const countdownText = document.getElementById('countdown-text');
  const directBtn = document.getElementById('direct-dl-btn');
  const directLabel = document.getElementById('direct-dl-label');
  const navVer = document.getElementById('dl-nav-ver');
  const fileMeta = document.getElementById('dl-file-meta');
  const shaLink = document.getElementById('dl-sha-link');

  /* -----------------------------------------------------------
   * 1. Subtle Ambient Motion (Scroll Progress, Aurora, Starfield)
   * --------------------------------------------------------- */
  function updateScrollEffects() {
    const scrollY = window.scrollY || 0;
    const maxScroll = Math.max(1, document.documentElement.scrollHeight - window.innerHeight);
    const progress = Math.max(0, Math.min(1, scrollY / maxScroll));

    if (progressBar) {
      progressBar.style.transform = `scaleX(${progress.toFixed(4)})`;
    }
    if (!REDUCED_MOTION) {
      if (orb1) orb1.style.transform = `translate3d(0, ${(scrollY * 0.14).toFixed(1)}px, 0)`;
      if (orb2) orb2.style.transform = `translate3d(0, ${(-scrollY * 0.09).toFixed(1)}px, 0)`;
      if (orb3) orb3.style.transform = `translate3d(0, ${(scrollY * 0.07).toFixed(1)}px, 0)`;
    }
  }

  window.addEventListener('scroll', updateScrollEffects, { passive: true });
  updateScrollEffects();

  if (ambientCanvas && !REDUCED_MOTION) {
    const ctx = ambientCanvas.getContext('2d');
    if (ctx) {
      let width = 0;
      let height = 0;
      let particles = [];
      let rafId = null;

      function resizeAmbient() {
        const dpr = Math.min(window.devicePixelRatio || 1, 2);
        width = window.innerWidth;
        height = window.innerHeight;
        ambientCanvas.width = Math.floor(width * dpr);
        ambientCanvas.height = Math.floor(height * dpr);
        ctx.setTransform(dpr, 0, 0, dpr, 0, 0);

        const count = Math.min(36, Math.max(18, Math.floor((width * height) / 48000)));
        particles = Array.from({ length: count }, (_, i) => ({
          x: Math.random() * width,
          y: Math.random() * height,
          r: 0.7 + Math.random() * 1.2,
          vx: (Math.random() - 0.5) * 0.11,
          vy: (Math.random() - 0.5) * 0.11,
          alpha: 0.1 + Math.random() * 0.25,
          hue: i % 3 === 0 ? '34, 211, 238' : i % 3 === 1 ? '177, 151, 252' : '226, 232, 240'
        }));
      }

      function renderAmbient() {
        if (!document.hidden) {
          ctx.clearRect(0, 0, width, height);
          for (let i = 0; i < particles.length; i++) {
            const p = particles[i];
            p.x += p.vx;
            p.y += p.vy;
            if (p.x < -10) p.x = width + 10;
            if (p.x > width + 10) p.x = -10;
            if (p.y < -10) p.y = height + 10;
            if (p.y > height + 10) p.y = -10;

            ctx.beginPath();
            ctx.arc(p.x, p.y, p.r, 0, Math.PI * 2);
            ctx.fillStyle = `rgba(${p.hue}, ${p.alpha})`;
            ctx.fill();
          }
        }
        rafId = requestAnimationFrame(renderAmbient);
      }

      window.addEventListener('resize', resizeAmbient, { passive: true });
      resizeAmbient();
      rafId = requestAnimationFrame(renderAmbient);
      window.addEventListener('beforeunload', () => {
        if (rafId) cancelAnimationFrame(rafId);
      });
    }
  }

  /* -----------------------------------------------------------
   * 2. Fast Latest Release Resolution & 3-Second Auto Download
   * --------------------------------------------------------- */
  function formatBytes(bytes) {
    if (!bytes || Number.isNaN(bytes)) return '';
    if (bytes >= 1024 * 1024) return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
    return `${Math.round(bytes / 1024)} KB`;
  }

  function parseSemver(tag) {
    const m = String(tag || '').match(/(\d+)\.(\d+)\.(\d+)/);
    return m ? [Number(m[1]), Number(m[2]), Number(m[3])] : null;
  }

  function isNewerOrEqualTag(remoteTag, currentTag) {
    const a = parseSemver(remoteTag);
    const b = parseSemver(currentTag);
    if (!a || !b) return Boolean(remoteTag);
    for (let i = 0; i < 3; i++) {
      if (a[i] !== b[i]) return a[i] > b[i];
    }
    return true;
  }

  function markDownloadStarted() {
    triggered = true;
    if (countdownTimer) {
      window.clearInterval(countdownTimer);
      countdownTimer = null;
    }
    if (countdownBox) countdownBox.classList.add('is-started');
    if (countdownText) {
      countdownText.textContent = '\u0130ndirme ba\u015Flad\u0131. Dosyaya \u00E7ift t\u0131klayarak a\u00E7abilirsin.';
    }
  }

  function triggerDownload() {
    if (triggered) return;
    markDownloadStarted();
    const a = document.createElement('a');
    a.href = downloadUrl;
    a.setAttribute('download', fileName);
    a.rel = 'noopener';
    a.style.display = 'none';
    document.body.appendChild(a);
    a.click();
    a.remove();
  }

  async function resolveLatestAsset() {
    const controller = typeof AbortController !== 'undefined' ? new AbortController() : null;
    const timeoutId = controller ? window.setTimeout(() => controller.abort(), 4000) : null;

    try {
      const res = await fetch(`https://api.github.com/repos/${REPO}/releases/latest`, {
        headers: { Accept: 'application/vnd.github+json' },
        signal: controller ? controller.signal : undefined
      });
      if (!res.ok) return;

      const rel = await res.json();
      if (!rel || typeof rel !== 'object') return;

      const tag = rel.tag_name || 'v9.0.0';
      const currentTag = navVer ? navVer.textContent.trim() : '';
      const displayTag = isNewerOrEqualTag(tag, currentTag) ? tag : (currentTag || tag);

      const assets = Array.isArray(rel.assets) ? rel.assets : [];
      const setupAsset = assets.find((a) => a && /Setup.*\.exe$/i.test(a.name));
      const exeAsset = assets.find((a) => a && /^AAE-Launcher\.exe$/i.test(a.name));
      const shaAsset = assets.find((a) => a && /SHA256SUMS\.txt$/i.test(a.name));
      const primary = setupAsset || exeAsset;

      if (navVer) navVer.textContent = displayTag;

      if (primary && primary.browser_download_url) {
        downloadUrl = primary.browser_download_url;
        fileName = primary.name || fileName;
        const sz = formatBytes(primary.size);

        if (directBtn) {
          directBtn.href = downloadUrl;
          directBtn.setAttribute('download', fileName);
        }
        if (directLabel && sz) {
          directLabel.textContent = `Hemen \u0130ndir (${sz})`;
        }
        if (fileMeta) {
          fileMeta.textContent = sz
            ? `${displayTag} \u00B7 Windows 10 & 11 \u00B7 ${sz}`
            : `${displayTag} \u00B7 Windows 10 & 11 \u00B7 \u00DCcretsiz \u00B7 Tek dosya`;
        }
      }

      if (shaAsset && shaAsset.browser_download_url && shaLink) {
        shaLink.href = shaAsset.browser_download_url;
      }
    } catch {
      // Keep direct latest download fallback cleanly
    } finally {
      if (timeoutId) window.clearTimeout(timeoutId);
    }
  }

  function initDownload() {
    if (directBtn) {
      directBtn.href = downloadUrl;
      directBtn.setAttribute('download', fileName);
      directBtn.addEventListener('click', () => {
        markDownloadStarted();
      });
    }

    // Fetch latest release metadata in parallel without stalling countdown
    resolveLatestAsset();

    let seconds = 3;
    countdownTimer = window.setInterval(() => {
      if (triggered) {
        window.clearInterval(countdownTimer);
        countdownTimer = null;
        return;
      }
      seconds -= 1;
      if (seconds > 0) {
        if (countdownText) {
          countdownText.textContent = `\u0130ndirme ${seconds} saniye i\u00E7inde ba\u015Fl\u0131yor...`;
        }
      } else {
        triggerDownload();
      }
    }, 1000);

    window.addEventListener('beforeunload', () => {
      if (countdownTimer) {
        window.clearInterval(countdownTimer);
        countdownTimer = null;
      }
    });
  }

  initDownload();
})();
