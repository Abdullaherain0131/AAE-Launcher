(() => {
  'use strict';

  const REPO = 'Abdullaherain0131/AAE-Launcher';
  // Keep site animations alive even when Windows "Best Performance" disables OS window animations
  const REDUCED_MOTION = false;

  /* -----------------------------------------------------------
   * 1. Frosted Navbar Scroll State & Mobile Drawer
   * --------------------------------------------------------- */
  const header = document.getElementById('site-header');
  const menuToggle = document.getElementById('menu-toggle');
  const mobileDrawer = document.getElementById('mobile-drawer');

  function updateHeader() {
    if (!header) return;
    header.classList.toggle('is-scrolled', window.scrollY > 24);
  }
  window.addEventListener('scroll', updateHeader, { passive: true });
  updateHeader();

  if (menuToggle && mobileDrawer) {
    const closeDrawer = () => {
      mobileDrawer.classList.remove('is-open');
      menuToggle.setAttribute('aria-expanded', 'false');
    };

    menuToggle.addEventListener('click', () => {
      const open = mobileDrawer.classList.toggle('is-open');
      menuToggle.setAttribute('aria-expanded', String(open));
    });

    mobileDrawer.querySelectorAll('a').forEach((link) => {
      link.addEventListener('click', closeDrawer);
    });

    window.addEventListener('keydown', (e) => {
      if (e.key === 'Escape' && mobileDrawer.classList.contains('is-open')) {
        closeDrawer();
      }
    });
  }

  /* -----------------------------------------------------------
   * 2. Scroll Progress Glow Bar + Aurora Parallax + Hero Lift
   * --------------------------------------------------------- */
  const progressBar = document.getElementById('scroll-progress');
  const orb1 = document.getElementById('orb-1');
  const orb2 = document.getElementById('orb-2');
  const orb3 = document.getElementById('orb-3');
  const stage = document.getElementById('preview-stage');
  const frame = document.getElementById('preview-frame');
  const sheen = document.getElementById('preview-sheen');

  let mouseRx = 0;
  let mouseRy = 0;
  let curRx = 0;
  let curRy = 0;
  let curScrollTilt = 0;
  let curScrollY = 0;
  let curScale = 1;
  let scrollRaf = null;

  if (stage && !REDUCED_MOTION) {
    stage.addEventListener('pointermove', (e) => {
      const rect = stage.getBoundingClientRect();
      const px = (e.clientX - rect.left) / Math.max(1, rect.width);
      const py = (e.clientY - rect.top) / Math.max(1, rect.height);
      mouseRy = (px - 0.5) * 8.5;
      mouseRx = (0.5 - py) * 6.5;

      if (sheen) {
        sheen.style.setProperty('--sx', `${(px * 100).toFixed(1)}%`);
        sheen.style.setProperty('--sy', `${(py * 100).toFixed(1)}%`);
      }
    });

    stage.addEventListener('pointerleave', () => {
      mouseRx = 0;
      mouseRy = 0;
    });
  }

  function tickScrollEffects() {
    if (!document.hidden) {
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

        if (frame) {
          const heroProg = Math.max(0, Math.min(1, scrollY / 560));
          const targetScrollTilt = (1 - heroProg) * 3.0;
          const targetScrollY = -heroProg * 14;
          const targetScale = 0.988 + heroProg * 0.022;

          curRx += (mouseRx - curRx) * 0.12;
          curRy += (mouseRy - curRy) * 0.12;
          curScrollTilt += (targetScrollTilt - curScrollTilt) * 0.1;
          curScrollY += (targetScrollY - curScrollY) * 0.1;
          curScale += (targetScale - curScale) * 0.1;

          const rx = curRx + curScrollTilt;
          frame.style.transform = `translate3d(0, ${curScrollY.toFixed(2)}px, 0) scale(${curScale.toFixed(4)}) rotateX(${rx.toFixed(2)}deg) rotateY(${curRy.toFixed(2)}deg)`;
        }
      }
    }

    if (!REDUCED_MOTION) {
      scrollRaf = requestAnimationFrame(tickScrollEffects);
    }
  }

  if (REDUCED_MOTION) {
    window.addEventListener('scroll', tickScrollEffects, { passive: true });
    tickScrollEffects();
  } else {
    scrollRaf = requestAnimationFrame(tickScrollEffects);
    window.addEventListener('beforeunload', () => {
      if (scrollRaf) cancelAnimationFrame(scrollRaf);
    });
  }

  /* -----------------------------------------------------------
   * 3. Scroll-Triggered Staggered Reveals (Blur-Decode)
   * --------------------------------------------------------- */
  const revealNodes = document.querySelectorAll('.reveal');
  if (revealNodes.length > 0) {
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
        { threshold: 0.06, rootMargin: '0px 0px -24px 0px' }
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
  }

  /* -----------------------------------------------------------
   * 4. Interactive 4-Tab Launcher Tour
   * --------------------------------------------------------- */
  const TOUR_VIEWS = {
    home: {
      img: 'launcher-preview.png?v=90',
      title: 'Ana Sayfa',
      desc: 'S\u00FCr\u00FCm\u00FCn\u00FC se\u00E7, tek t\u0131kla oyuna gir.'
    },
    versions: {
      img: 'previews/versions.png?v=90',
      title: 'S\u00FCr\u00FCmler',
      desc: '1.8.9\u2019dan en yeni s\u00FCr\u00FCme kadar tek t\u0131kla indir ve ge\u00E7i\u015F yap.'
    },
    wardrobe: {
      img: 'previews/wardrobe.png?v=90',
      title: 'Skin & Pelerin',
      desc: 'Kendi skinini ve AAE pelerinini 3D d\u00F6nd\u00FCrerek incele, istedi\u011Fin an de\u011Fi\u015Ftir.'
    },
    store: {
      img: 'previews/store.png?v=90',
      title: 'Modlar',
      desc: 'Haz\u0131r mod paketlerini ve shader\u2019lar\u0131 tek t\u0131kla kur.'
    }
  };

  const tourImg = document.getElementById('tour-img');
  const tourTitle = document.getElementById('tour-title');
  const tourDesc = document.getElementById('tour-desc');
  const tourTabs = Array.from(document.querySelectorAll('.tour-tab'));
  let activeTourKey = 'home';
  let tourSwapTimer = null;

  function activateTourTab(btn) {
    const key = btn.getAttribute('data-tour');
    const view = key && TOUR_VIEWS[key];
    if (!view || !tourImg || key === activeTourKey) return;

    activeTourKey = key;
    tourTabs.forEach((b) => {
      const active = b === btn;
      b.classList.toggle('is-active', active);
      b.setAttribute('aria-selected', String(active));
    });

    if (tourSwapTimer) clearTimeout(tourSwapTimer);
    tourImg.classList.add('is-switching');
    tourSwapTimer = setTimeout(() => {
      tourImg.src = view.img;
      tourImg.alt = `AAE Launcher ${view.title}`;
      if (tourTitle) tourTitle.textContent = view.title;
      if (tourDesc) tourDesc.textContent = view.desc;
      tourImg.classList.remove('is-switching');
    }, 150);
  }

  tourTabs.forEach((btn, index) => {
    btn.addEventListener('click', () => activateTourTab(btn));
    btn.addEventListener('keydown', (e) => {
      if (e.key !== 'ArrowRight' && e.key !== 'ArrowLeft') return;
      e.preventDefault();
      const nextIdx = (index + (e.key === 'ArrowRight' ? 1 : -1) + tourTabs.length) % tourTabs.length;
      const nextBtn = tourTabs[nextIdx];
      if (nextBtn) {
        nextBtn.focus();
        activateTourTab(nextBtn);
      }
    });
  });

  /* -----------------------------------------------------------
   * 5. Cursor-Following Spotlight on Feature Cards
   * --------------------------------------------------------- */
  if (!REDUCED_MOTION) {
    document.querySelectorAll('.spotlight-card').forEach((card) => {
      card.addEventListener('pointermove', (e) => {
        const rect = card.getBoundingClientRect();
        card.style.setProperty('--mx', `${(e.clientX - rect.left).toFixed(1)}px`);
        card.style.setProperty('--my', `${(e.clientY - rect.top).toFixed(1)}px`);
      });
    });
  }

  /* -----------------------------------------------------------
   * 6. Silky-Smooth 1-FPS Scrub Slider & Live Motion Simulator
   * --------------------------------------------------------- */
  const SCENARIOS = {
    world: { stdFps: 60, ratio: 4.3, stutterChance: 0.04, stutterMs: 28 },
    chunks: { stdFps: 38, ratio: 5.6, stutterChance: 0.11, stutterMs: 52 },
    pvp: { stdFps: 52, ratio: 4.8, stutterChance: 0.07, stutterMs: 36 }
  };

  let activeScenario = SCENARIOS.world;
  let stdTargetFps = activeScenario.stdFps;
  let displayedAaeFps = Math.round(stdTargetFps * activeScenario.ratio);
  let displayedStdFps = stdTargetFps;
  let liveNoise = 1;
  let scrubbingFps = false;

  const fpsSlider = document.getElementById('fps-slider');
  const fpsTrackHit = document.getElementById('fps-track-hit');
  const fpsThumbVisual = document.getElementById('fps-thumb-visual');
  const ratioEl = document.getElementById('bench-ratio');
  const aaeReadout = document.getElementById('readout-aae-fps');
  const aaeWrap = document.getElementById('readout-aae-wrap');
  const stdReadout = document.getElementById('readout-std-fps');
  const aaeBar = document.getElementById('bar-aae');
  const stdBar = document.getElementById('bar-std');
  const aaeTrackWrap = document.getElementById('aae-track-wrap');
  const aaeGlow = document.getElementById('aae-glow');
  const simAaeFpsEl = document.getElementById('sim-aae-fps');
  const simStdFpsEl = document.getElementById('sim-std-fps');

  const MIN_FPS = Number(fpsSlider?.min) || 10;
  const TRACK_FPS = Number(fpsSlider?.max) || 400;
  const PEAK_FPS = TRACK_FPS * 4.5;

  // Upgrade range input step to 1 FPS so keyboard & programmatic values never snap by 5
  if (fpsSlider) {
    fpsSlider.step = '1';
  }

  function renderBenchUI(animateNumbers) {
    const stdVal = Math.max(MIN_FPS, Math.min(TRACK_FPS, Math.round(stdTargetFps)));
    const rawAae = Math.round(stdVal * activeScenario.ratio * (scrubbingFps ? 1 : liveNoise));
    const ratioStr = activeScenario.ratio.toFixed(1).replace('.', ',');

    const overloaded = rawAae > TRACK_FPS;
    const overload = Math.max(0, Math.min(1, (rawAae - TRACK_FPS) / (PEAK_FPS - TRACK_FPS)));

    if (!animateNumbers) {
      displayedAaeFps = rawAae;
      displayedStdFps = stdVal;
    } else {
      displayedAaeFps += (rawAae - displayedAaeFps) * 0.25;
      displayedStdFps += (stdVal - displayedStdFps) * 0.35;
    }

    const shownAae = Math.round(displayedAaeFps);
    const shownStd = Math.round(displayedStdFps);

    if (ratioEl) ratioEl.textContent = `${ratioStr}\u00D7`;
    if (aaeReadout) aaeReadout.textContent = String(shownAae);
    if (stdReadout) stdReadout.textContent = String(shownStd);
    if (simAaeFpsEl) simAaeFpsEl.textContent = `${shownAae} FPS`;
    if (simStdFpsEl) simStdFpsEl.textContent = `${shownStd} FPS`;

    const aaePct = Math.min(100, (rawAae / TRACK_FPS) * 100);
    const stdPct = Math.max(0, Math.min(100, ((stdVal - MIN_FPS) / (TRACK_FPS - MIN_FPS)) * 100));
    if (aaeBar) aaeBar.style.setProperty('--fill', `${aaePct.toFixed(2)}%`);
    if (stdBar) stdBar.style.setProperty('--fill', `${Math.max(2.5, stdPct).toFixed(2)}%`);
    if (fpsThumbVisual) fpsThumbVisual.style.left = `${stdPct.toFixed(2)}%`;

    if (aaeTrackWrap && aaeGlow && aaeWrap) {
      aaeTrackWrap.classList.toggle('is-overloaded', overloaded);
      aaeTrackWrap.classList.toggle('overload-shake', overloaded && !REDUCED_MOTION);
      aaeWrap.classList.toggle('overload-shake', overloaded && !REDUCED_MOTION);

      if (overloaded) {
        const amp = (0.35 + overload * 1.8).toFixed(2);
        const shakeDur = `${(0.24 - overload * 0.13).toFixed(2)}s`;
        const flowDur = `${(1.15 - overload * 0.75).toFixed(2)}s`;
        aaeTrackWrap.style.setProperty('--amp', amp);
        aaeTrackWrap.style.setProperty('--shake', shakeDur);
        aaeTrackWrap.style.setProperty('--flow', flowDur);
        aaeWrap.style.setProperty('--amp', (overload * 1.1).toFixed(2));
        aaeWrap.style.setProperty('--shake', shakeDur);
        aaeWrap.style.textShadow = `0 0 ${8 + Math.round(overload * 18)}px rgba(139, 92, 246, ${(0.4 + overload * 0.5).toFixed(2)})`;
        aaeGlow.style.opacity = (0.32 + overload * 0.55).toFixed(2);
      } else {
        aaeWrap.style.textShadow = 'none';
        aaeGlow.style.opacity = '0';
      }
    }
  }

  function setStdFps(val) {
    const clamped = Math.max(MIN_FPS, Math.min(TRACK_FPS, Math.round(val)));
    stdTargetFps = clamped;
    if (fpsSlider && Number(fpsSlider.value) !== clamped) {
      fpsSlider.value = String(clamped);
    }
    renderBenchUI(false);
  }

  if (fpsSlider) {
    const syncFromSlider = () => setStdFps(Number(fpsSlider.value) || 60);
    fpsSlider.addEventListener('input', syncFromSlider);
    fpsSlider.addEventListener('change', syncFromSlider);
  }

  // Direct 1-FPS pointer scrubbing on the FPS track container (mouse, touch, synthetic CDP)
  if (fpsTrackHit) {
    const scrubFromX = (clientX) => {
      const rect = fpsTrackHit.getBoundingClientRect();
      const ratio = Math.max(0, Math.min(1, (clientX - rect.left) / Math.max(1, rect.width)));
      setStdFps(MIN_FPS + ratio * (TRACK_FPS - MIN_FPS));
    };

    const onFpsMove = (e) => {
      if (!scrubbingFps) return;
      scrubFromX(e.clientX);
    };

    const stopFpsScrub = (e) => {
      if (!scrubbingFps) return;
      scrubbingFps = false;
      fpsTrackHit.classList.remove('is-dragging');
      if (stdBar) stdBar.style.transition = '';
      if (aaeBar) aaeBar.style.transition = '';
      window.removeEventListener('pointermove', onFpsMove);
      window.removeEventListener('pointerup', stopFpsScrub);
      window.removeEventListener('pointercancel', stopFpsScrub);
      try {
        if (e && typeof e.pointerId === 'number') {
          fpsTrackHit.releasePointerCapture(e.pointerId);
        }
      } catch {
        // ignore synthetic events without active capture
      }
    };

    fpsTrackHit.addEventListener('pointerdown', (e) => {
      e.preventDefault();
      scrubbingFps = true;
      liveNoise = 1;
      fpsTrackHit.classList.add('is-dragging');
      if (stdBar) stdBar.style.transition = 'none';
      if (aaeBar) aaeBar.style.transition = 'none';
      window.addEventListener('pointermove', onFpsMove);
      window.addEventListener('pointerup', stopFpsScrub);
      window.addEventListener('pointercancel', stopFpsScrub);
      try {
        fpsTrackHit.setPointerCapture(e.pointerId);
      } catch {
        // window listeners keep drag alive for synthetic events
      }
      scrubFromX(e.clientX);
    });
  }

  if (fpsSlider || fpsTrackHit || aaeReadout || stdReadout) {
    renderBenchUI(false);

    const scenarioTabs = document.querySelectorAll('.scenario-tab');
    scenarioTabs.forEach((btn) => {
      btn.addEventListener('click', () => {
        const key = btn.getAttribute('data-scenario');
        if (!key || !SCENARIOS[key]) return;
        activeScenario = SCENARIOS[key];
        liveNoise = 1;
        setStdFps(activeScenario.stdFps);

        scenarioTabs.forEach((b) => {
          const active = b === btn;
          b.classList.toggle('is-active', active);
          b.setAttribute('aria-selected', String(active));
        });
      });
    });

    if (!REDUCED_MOTION) {
      const noiseTimer = window.setInterval(() => {
        if (document.hidden || scrubbingFps) return;
        liveNoise = 1 + (Math.random() * 2 - 1) * 0.018;
        renderBenchUI(true);
      }, 550);
      window.addEventListener('beforeunload', () => window.clearInterval(noiseTimer));
    }
  }

  // Live Split-View Dual-Motion Canvas (60 vs 240+ FPS)
  const simViewport = document.getElementById('sim-viewport');
  const simCanvas = document.getElementById('motion-sim-canvas');
  const simDivider = document.getElementById('sim-divider');

  if (simViewport && simCanvas) {
    const sCtx = simCanvas.getContext('2d');
    if (sCtx) {
      let splitPct = 0.52;
      let draggingSplit = false;
      let sw = 0;
      let sh = 0;
      let simRaf = null;
      let lastTime = performance.now();
      let smoothPhase = 0;
      let steppedPhase = 0;
      let stdAccum = 0;
      let stutterHold = 0;

      const TRACE_LEN = 96;
      const aaeTrace = new Float32Array(TRACE_LEN).fill(3.8);
      const stdTrace = new Float32Array(TRACE_LEN).fill(16.7);
      let traceTick = 0;

      function drawIsoCube(cx, cy, s, isAae) {
        const h = s * 0.56;
        const w = s * 0.88;

        sCtx.beginPath();
        sCtx.moveTo(cx, cy - h);
        sCtx.lineTo(cx + w * 0.5, cy - h * 0.45);
        sCtx.lineTo(cx, cy + h * 0.1);
        sCtx.lineTo(cx - w * 0.5, cy - h * 0.45);
        sCtx.closePath();
        sCtx.fillStyle = isAae ? 'rgba(34, 211, 238, 0.5)' : 'rgba(148, 163, 184, 0.28)';
        sCtx.fill();

        sCtx.beginPath();
        sCtx.moveTo(cx - w * 0.5, cy - h * 0.45);
        sCtx.lineTo(cx, cy + h * 0.1);
        sCtx.lineTo(cx, cy + h * 0.85);
        sCtx.lineTo(cx - w * 0.5, cy + h * 0.3);
        sCtx.closePath();
        sCtx.fillStyle = isAae ? 'rgba(124, 58, 237, 0.6)' : 'rgba(100, 116, 139, 0.26)';
        sCtx.fill();

        sCtx.beginPath();
        sCtx.moveTo(cx + w * 0.5, cy - h * 0.45);
        sCtx.lineTo(cx, cy + h * 0.1);
        sCtx.lineTo(cx, cy + h * 0.85);
        sCtx.lineTo(cx + w * 0.5, cy + h * 0.3);
        sCtx.closePath();
        sCtx.fillStyle = isAae ? 'rgba(79, 70, 229, 0.44)' : 'rgba(71, 85, 105, 0.22)';
        sCtx.fill();

        sCtx.strokeStyle = isAae ? 'rgba(103, 232, 249, 0.8)' : 'rgba(203, 213, 225, 0.34)';
        sCtx.lineWidth = 1.1;
        sCtx.beginPath();
        sCtx.moveTo(cx, cy - h);
        sCtx.lineTo(cx + w * 0.5, cy - h * 0.45);
        sCtx.lineTo(cx + w * 0.5, cy + h * 0.3);
        sCtx.lineTo(cx, cy + h * 0.85);
        sCtx.lineTo(cx - w * 0.5, cy + h * 0.3);
        sCtx.lineTo(cx - w * 0.5, cy - h * 0.45);
        sCtx.closePath();
        sCtx.stroke();
      }

      function drawVoxelScene(phase, isAae) {
        const horizonY = sh * 0.43;
        const groundH = sh * 0.31;

        const sky = sCtx.createLinearGradient(0, 0, 0, horizonY + groundH);
        if (isAae) {
          sky.addColorStop(0, '#0a1026');
          sky.addColorStop(0.58, '#141d42');
          sky.addColorStop(1, '#090d1b');
        } else {
          sky.addColorStop(0, '#0a0c14');
          sky.addColorStop(0.58, '#171722');
          sky.addColorStop(1, '#0a0b12');
        }
        sCtx.fillStyle = sky;
        sCtx.fillRect(0, 0, sw, sh);

        const glow = sCtx.createRadialGradient(sw * 0.5, horizonY, 10, sw * 0.5, horizonY, sw * 0.55);
        if (isAae) {
          glow.addColorStop(0, 'rgba(34, 211, 238, 0.24)');
          glow.addColorStop(0.5, 'rgba(139, 92, 246, 0.14)');
          glow.addColorStop(1, 'rgba(0, 0, 0, 0)');
        } else {
          glow.addColorStop(0, 'rgba(245, 158, 11, 0.11)');
          glow.addColorStop(1, 'rgba(0, 0, 0, 0)');
        }
        sCtx.fillStyle = glow;
        sCtx.fillRect(0, 0, sw, horizonY + groundH);

        sCtx.save();
        sCtx.strokeStyle = isAae ? 'rgba(34, 211, 238, 0.28)' : 'rgba(148, 163, 184, 0.18)';
        sCtx.lineWidth = 1;

        const cols = 14;
        const scrollX = (phase * 78) % 64;
        for (let i = -cols; i <= cols; i++) {
          const xTop = sw * 0.5 + i * 32 - scrollX * 0.35;
          const xBot = sw * 0.5 + i * 102 - scrollX * 1.15;
          sCtx.beginPath();
          sCtx.moveTo(xTop, horizonY);
          sCtx.lineTo(xBot, horizonY + groundH);
          sCtx.stroke();
        }
        for (let r = 0; r <= 7; r++) {
          const t = (r / 7) ** 1.65;
          const y = horizonY + t * groundH;
          sCtx.beginPath();
          sCtx.moveTo(0, y);
          sCtx.lineTo(sw, y);
          sCtx.stroke();
        }

        const blocks = [
          { offset: 0.08, y: 0.36, size: 38, speed: 1.0 },
          { offset: 0.34, y: 0.27, size: 28, speed: 0.78 },
          { offset: 0.62, y: 0.41, size: 46, speed: 1.22 },
          { offset: 0.86, y: 0.31, size: 32, speed: 0.92 }
        ];

        for (let i = 0; i < blocks.length; i++) {
          const b = blocks[i];
          const progress = (b.offset + phase * 0.16 * b.speed) % 1.18;
          const bx = progress * (sw + 84) - 42;
          const by = sh * b.y + Math.sin(phase * 2.2 + i * 1.7) * 9;
          drawIsoCube(bx, by, b.size, isAae);
        }
        sCtx.restore();

        // Bottom Smoothness Frametime Trace
        const chartTop = sh * 0.74;
        const chartH = sh - chartTop - 12;
        sCtx.fillStyle = 'rgba(5, 7, 14, 0.9)';
        sCtx.fillRect(0, chartTop - 6, sw, sh - chartTop + 6);

        sCtx.strokeStyle = 'rgba(255, 255, 255, 0.08)';
        sCtx.lineWidth = 1;
        sCtx.beginPath();
        sCtx.moveTo(0, chartTop - 6);
        sCtx.lineTo(sw, chartTop - 6);
        sCtx.stroke();

        const y60 = chartTop + chartH - (16.6 / 52) * chartH;
        sCtx.strokeStyle = 'rgba(255, 255, 255, 0.12)';
        sCtx.setLineDash([4, 4]);
        sCtx.beginPath();
        sCtx.moveTo(0, y60);
        sCtx.lineTo(sw, y60);
        sCtx.stroke();
        sCtx.setLineDash([]);

        sCtx.fillStyle = 'rgba(161, 172, 194, 0.72)';
        sCtx.font = '500 10px "Inter", sans-serif';
        sCtx.fillText(
          isAae ? 'Ak\u0131c\u0131 (Tak\u0131lma yok)' : 'Tak\u0131lma anlar\u0131',
          isAae ? 14 : Math.max(14, sw - 92),
          chartTop + 10
        );

        const trace = isAae ? aaeTrace : stdTrace;
        sCtx.beginPath();
        for (let i = 0; i < TRACE_LEN; i++) {
          const x = (i / (TRACE_LEN - 1)) * sw;
          const ms = Math.min(50, trace[i]);
          const y = chartTop + chartH - (ms / 52) * chartH;
          if (i === 0) sCtx.moveTo(x, y);
          else sCtx.lineTo(x, y);
        }
        sCtx.strokeStyle = isAae ? '#22d3ee' : '#f59e0b';
        sCtx.lineWidth = 2;
        sCtx.stroke();

        sCtx.lineTo(sw, chartTop + chartH);
        sCtx.lineTo(0, chartTop + chartH);
        sCtx.closePath();
        const fillGrad = sCtx.createLinearGradient(0, chartTop, 0, chartTop + chartH);
        if (isAae) {
          fillGrad.addColorStop(0, 'rgba(34, 211, 238, 0.34)');
          fillGrad.addColorStop(1, 'rgba(34, 211, 238, 0.02)');
        } else {
          fillGrad.addColorStop(0, 'rgba(245, 158, 11, 0.34)');
          fillGrad.addColorStop(1, 'rgba(245, 158, 11, 0.02)');
        }
        sCtx.fillStyle = fillGrad;
        sCtx.fill();
      }

      function drawFrame() {
        if (!sw || !sh) return;
        const splitX = sw * splitPct;

        sCtx.save();
        sCtx.beginPath();
        sCtx.rect(0, 0, splitX, sh);
        sCtx.clip();
        drawVoxelScene(smoothPhase, true);
        sCtx.restore();

        sCtx.save();
        sCtx.beginPath();
        sCtx.rect(splitX, 0, sw - splitX, sh);
        sCtx.clip();
        drawVoxelScene(steppedPhase, false);
        sCtx.restore();
      }

      function applySplit(clientX) {
        const rect = simViewport.getBoundingClientRect();
        splitPct = Math.max(0.06, Math.min(0.94, (clientX - rect.left) / Math.max(1, rect.width)));
        if (simDivider) simDivider.style.left = `${(splitPct * 100).toFixed(2)}%`;
        drawFrame();
      }

      const onSplitMove = (e) => {
        if (!draggingSplit) return;
        applySplit(e.clientX);
      };

      const stopSplit = (e) => {
        if (!draggingSplit) return;
        draggingSplit = false;
        simViewport.classList.remove('is-dragging');
        window.removeEventListener('pointermove', onSplitMove);
        window.removeEventListener('pointerup', stopSplit);
        window.removeEventListener('pointercancel', stopSplit);
        try {
          if (e && typeof e.pointerId === 'number') {
            simViewport.releasePointerCapture(e.pointerId);
          }
        } catch {
          // ignore synthetic events
        }
      };

      simViewport.addEventListener('pointerdown', (e) => {
        e.preventDefault();
        draggingSplit = true;
        simViewport.classList.add('is-dragging');
        window.addEventListener('pointermove', onSplitMove);
        window.addEventListener('pointerup', stopSplit);
        window.addEventListener('pointercancel', stopSplit);
        try {
          simViewport.setPointerCapture(e.pointerId);
        } catch {
          // window listeners handle synthetic events cleanly
        }
        applySplit(e.clientX);
      });

      function resizeSim() {
        const rect = simViewport.getBoundingClientRect();
        const dpr = Math.min(window.devicePixelRatio || 1, 2);
        sw = Math.max(320, Math.round(rect.width));
        sh = Math.max(360, Math.round(rect.height));
        simCanvas.width = Math.floor(sw * dpr);
        simCanvas.height = Math.floor(sh * dpr);
        sCtx.setTransform(dpr, 0, 0, dpr, 0, 0);
        drawFrame();
      }

      window.addEventListener('resize', resizeSim, { passive: true });
      if ('ResizeObserver' in window) {
        new ResizeObserver(resizeSim).observe(simViewport);
      }

      function tickSim(now) {
        const dt = Math.min(0.05, Math.max(0, (now - lastTime) / 1000));
        lastTime = now;

        if (!document.hidden) {
          smoothPhase += dt;

          const simStdRate = Math.max(12, Math.min(42, stdTargetFps * 0.45));
          const stepInterval = 1 / simStdRate;
          if (stutterHold > 0) {
            stutterHold -= dt;
          } else {
            stdAccum += dt;
            if (stdAccum >= stepInterval) {
              steppedPhase = smoothPhase;
              stdAccum = 0;
              if (Math.random() < activeScenario.stutterChance * 0.5) {
                stutterHold = activeScenario.stutterMs / 1000;
              }
            }
          }

          traceTick += dt;
          if (traceTick >= 0.06) {
            traceTick = 0;
            aaeTrace.copyWithin(0, 1);
            stdTrace.copyWithin(0, 1);

            const baseAaeMs = 1000 / Math.max(60, stdTargetFps * activeScenario.ratio);
            aaeTrace[TRACE_LEN - 1] = Math.max(1.2, baseAaeMs + (Math.random() - 0.5) * 0.6);

            const baseStdMs = 1000 / Math.max(15, stdTargetFps);
            const spike =
              Math.random() < activeScenario.stutterChance
                ? activeScenario.stutterMs * (0.65 + Math.random() * 0.5)
                : 0;
            stdTrace[TRACE_LEN - 1] = Math.min(50, baseStdMs + (Math.random() - 0.5) * 3.2 + spike);
          }

          drawFrame();
        }

        if (!REDUCED_MOTION) {
          simRaf = requestAnimationFrame(tickSim);
        }
      }

      for (let i = 0; i < TRACE_LEN; i++) {
        aaeTrace[i] = 3.6 + Math.sin(i * 0.35) * 0.45;
        const spike = i % 19 === 0 ? 22 : i % 31 === 0 ? 15 : 0;
        stdTrace[i] = 16.5 + Math.sin(i * 0.5) * 2.4 + spike;
      }
      resizeSim();
      drawFrame();
      tickSim(performance.now());
      window.addEventListener('beforeunload', () => {
        if (simRaf) cancelAnimationFrame(simRaf);
      });
    }
  }

  /* -----------------------------------------------------------
   * 7. Interactive Launch Speed Race ("Açılış Hızı")
   * --------------------------------------------------------- */
  const raceCard = document.getElementById('acilis-hizi');
  const raceAaeBar = document.getElementById('race-aae-bar');
  const raceStdBar = document.getElementById('race-std-bar');
  const raceAaeTime = document.getElementById('race-aae-time');
  const raceStdTime = document.getElementById('race-std-time');
  const raceAaeDone = document.getElementById('race-aae-done');
  const raceStdDone = document.getElementById('race-std-done');
  const raceReplayBtn = document.getElementById('race-replay-btn');

  if (raceCard && raceAaeBar && raceStdBar) {
    const AAE_SEC = 4.0;
    const STD_SEC = 28.0;
    const PLAYBACK_SPEED = 4.5;
    let raceRaf = null;
    let raceStart = 0;
    let hasAutoStarted = false;

    function runLaunchRace() {
      if (raceRaf) cancelAnimationFrame(raceRaf);
      raceStart = performance.now();
      if (raceAaeDone) raceAaeDone.classList.remove('is-done');
      if (raceStdDone) raceStdDone.classList.remove('is-done');

      function stepRace(now) {
        const simSec = Math.max(0, ((now - raceStart) / 1000) * PLAYBACK_SPEED);
        const aaeSec = Math.min(AAE_SEC, simSec);
        const stdSec = Math.min(STD_SEC, simSec);

        raceAaeBar.style.width = `${((aaeSec / AAE_SEC) * 100).toFixed(1)}%`;
        raceStdBar.style.width = `${((stdSec / STD_SEC) * 100).toFixed(1)}%`;

        if (raceAaeTime) raceAaeTime.textContent = `${aaeSec.toFixed(1)} sn`;
        if (raceStdTime) raceStdTime.textContent = `${stdSec.toFixed(1)} sn`;

        if (aaeSec >= AAE_SEC && raceAaeDone) raceAaeDone.classList.add('is-done');
        if (stdSec >= STD_SEC && raceStdDone) raceStdDone.classList.add('is-done');

        if (simSec < STD_SEC) {
          raceRaf = requestAnimationFrame(stepRace);
        } else {
          raceRaf = null;
        }
      }

      raceRaf = requestAnimationFrame(stepRace);
    }

    if (raceReplayBtn) {
      raceReplayBtn.addEventListener('click', runLaunchRace);
    }

    if ('IntersectionObserver' in window) {
      const raceObs = new IntersectionObserver(
        (entries) => {
          if (entries.some((e) => e.isIntersecting) && !hasAutoStarted) {
            hasAutoStarted = true;
            runLaunchRace();
            raceObs.disconnect();
          }
        },
        { threshold: 0.25 }
      );
      raceObs.observe(raceCard);
    } else {
      runLaunchRace();
    }

    window.addEventListener('beforeunload', () => {
      if (raceRaf) cancelAnimationFrame(raceRaf);
    });
  }

  /* -----------------------------------------------------------
   * 8. Subtle Ambient Starfield Canvas
   * --------------------------------------------------------- */
  const ambientCanvas = document.getElementById('ambient-canvas');
  if (ambientCanvas && !REDUCED_MOTION) {
    const ctx = ambientCanvas.getContext('2d');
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
        ambientCanvas.width = Math.floor(width * dpr);
        ambientCanvas.height = Math.floor(height * dpr);
        ctx.setTransform(dpr, 0, 0, dpr, 0, 0);

        const count = Math.min(48, Math.max(22, Math.floor((width * height) / 40000)));
        particles = Array.from({ length: count }, (_, i) => ({
          x: Math.random() * width,
          y: Math.random() * height,
          r: 0.7 + Math.random() * 1.3,
          vx: (Math.random() - 0.5) * 0.13,
          vy: (Math.random() - 0.5) * 0.13,
          alpha: 0.1 + Math.random() * 0.28,
          hue: i % 3 === 0 ? '34, 211, 238' : i % 3 === 1 ? '177, 151, 252' : '226, 232, 240'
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
        if (!document.hidden) {
          ctx.clearRect(0, 0, width, height);
          const shiftX = (pointerX - 0.5) * 14;
          const shiftY = (pointerY - 0.5) * 10;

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
   * 9. Live GitHub Releases Version & SHA-256 Sync
   * --------------------------------------------------------- */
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

  async function loadLatestRelease() {
    const navVer = document.getElementById('nav-ver');
    const heroVer = document.getElementById('hero-ver-text');
    const footerSha = document.getElementById('footer-sha-link');
    if (!navVer && !heroVer && !footerSha) return;

    const controller = typeof AbortController !== 'undefined' ? new AbortController() : null;
    const timeoutId = controller ? window.setTimeout(() => controller.abort(), 5000) : null;

    try {
      const res = await fetch(`https://api.github.com/repos/${REPO}/releases/latest`, {
        headers: { Accept: 'application/vnd.github+json' },
        signal: controller ? controller.signal : undefined
      });
      if (!res.ok) return;

      const latest = await res.json();
      if (!latest || typeof latest !== 'object') return;

      const tag = latest.tag_name;
      const currentTag = navVer ? navVer.textContent.trim() : '';

      if (tag && isNewerOrEqualTag(tag, currentTag)) {
        if (navVer) navVer.textContent = tag;
        if (heroVer) heroVer.textContent = `${tag} \u00B7 Windows 10 & 11`;
      }

      const assets = Array.isArray(latest.assets) ? latest.assets : [];
      const shaAsset = assets.find((a) => a && /SHA256SUMS\.txt$/i.test(a.name));
      if (shaAsset && shaAsset.browser_download_url && footerSha) {
        footerSha.href = shaAsset.browser_download_url;
      }
    } catch {
      // Static fallback already rendered cleanly
    } finally {
      if (timeoutId) window.clearTimeout(timeoutId);
    }
  }

  loadLatestRelease();
})();
