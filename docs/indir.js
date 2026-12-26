(() => {
  'use strict';

  const REPO = 'Abdullaherain0131/AAE-Launcher';
  let downloadUrl = `https://github.com/${REPO}/releases/latest/download/AAE-Launcher.exe`;
  let fileName = 'AAE-Launcher.exe';
  let triggered = false;

  const countdownText = document.getElementById('countdown-text');
  const directBtn = document.getElementById('direct-dl-btn');
  const directLabel = document.getElementById('direct-dl-label');
  const navVer = document.getElementById('dl-nav-ver');
  const fileMeta = document.getElementById('dl-file-meta');
  const shaLink = document.getElementById('dl-sha-link');
  const cardBtn = document.getElementById('card-dl-btn');
  const cardSize = document.getElementById('card-file-size');

  function formatBytes(bytes) {
    if (!bytes || Number.isNaN(bytes)) return '';
    if (bytes >= 1024 * 1024) return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
    return `${Math.round(bytes / 1024)} KB`;
  }

  function triggerDownload() {
    if (triggered) return;
    triggered = true;
    const a = document.createElement('a');
    a.href = downloadUrl;
    a.setAttribute('download', fileName);
    a.style.display = 'none';
    document.body.appendChild(a);
    a.click();
    a.remove();
    if (countdownText) {
      countdownText.textContent = '\u0130ndirme ba\u015Flad\u0131. Dosyaya \u00E7ift t\u0131klayarak a\u00E7abilirsin.';
    }
  }

  async function initDownload() {
    try {
      const res = await fetch(`https://api.github.com/repos/${REPO}/releases/latest`, {
        headers: { Accept: 'application/vnd.github+json' }
      });
      if (res.ok) {
        const rel = await res.json();
        const tag = rel.tag_name || 'v7.1.0';
        const assets = Array.isArray(rel.assets) ? rel.assets : [];
        const setupAsset = assets.find((a) => /Setup.*\.exe$/i.test(a.name));
        const exeAsset = assets.find((a) => /^AAE-Launcher\.exe$/i.test(a.name));
        const shaAsset = assets.find((a) => /SHA256SUMS\.txt$/i.test(a.name));
        const primary = setupAsset || exeAsset;

        if (navVer) navVer.textContent = tag;
        if (primary) {
          downloadUrl = primary.browser_download_url;
          fileName = primary.name;
          const sz = formatBytes(primary.size);
          if (directBtn) directBtn.href = downloadUrl;
          if (directLabel) directLabel.textContent = `Hemen \u0130ndir (${sz})`;
          if (fileMeta) fileMeta.textContent = `${tag} \u00B7 Windows 10 & 11 \u00B7 ${sz}`;
          if (cardBtn) cardBtn.href = downloadUrl;
          if (cardSize) cardSize.textContent = sz;
        }
        if (shaAsset && shaLink) {
          shaLink.href = shaAsset.browser_download_url;
        }
      }
    } catch {
      // Keep direct latest download fallback
    }

    if (directBtn) {
      directBtn.addEventListener('click', () => {
        triggered = true;
        if (countdownText) {
          countdownText.textContent = '\u0130ndirme ba\u015Flad\u0131. Dosyaya \u00E7ift t\u0131klayarak a\u00E7abilirsin.';
        }
      });
    }

    // 3-second automatic download countdown
    let seconds = 3;
    const timer = window.setInterval(() => {
      seconds -= 1;
      if (triggered) {
        window.clearInterval(timer);
        return;
      }
      if (seconds > 0) {
        if (countdownText) {
          countdownText.textContent = `\u0130ndirme ${seconds} saniye i\u00E7inde ba\u015Fl\u0131yor...`;
        }
      } else {
        window.clearInterval(timer);
        triggerDownload();
      }
    }, 1000);
  }

  initDownload();
})();
