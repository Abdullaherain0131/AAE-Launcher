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
   * 5. Horizon-Caliber Interactive FPS & Live Motion Simulator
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

  const TRACK_FPS = 400;
  const PEAK_FPS = TRACK_FPS * 4.5;

  const fpsSlider = document.getElementById('fps-slider');
  const ratioEl = document.getElementById('bench-ratio');
  const aaeReadout = document.getElementById('readout-aae-fps');
  const aaeWrap = document.getElementById('readout-aae-wrap');
  const aaeMsReadout = document.getElementById('readout-aae-ms');
  const stdReadout = document.getElementById('readout-std-fps');
  const stdMsReadout = document.getElementById('readout-std-ms');
  const aaeBar = document.getElementById('bar-aae');
  const stdBar = document.getElementById('bar-std');
  const aaeTrackWrap = document.getElementById('aae-track-wrap');
  const aaeGlow = document.getElementById('aae-glow');
  const statLow1 = document.getElementById('stat-low1');
  const statGain = document.getElementById('stat-gain');
  const simAaeFpsEl = document.getElementById('sim-aae-fps');
  const simStdFpsEl = document.getElementById('sim-std-fps');
  const simAaeMsEl = document.getElementById('sim-aae-ms');
  const simStdMsEl = document.getElementById('sim-std-ms');

  function renderBenchUI(animateNumbers) {
    const stdVal = Math.max(10, Math.min(TRACK_FPS, Math.round(stdTargetFps)));
    const rawAae = Math.round(stdVal * activeScenario.ratio * liveNoise);
    const stdMs = (1000 / stdVal).toFixed(1);
    const aaeMs = (1000 / Math.max(1, rawAae)).toFixed(1);
    const ratioStr = activeScenario.ratio.toFixed(1).replace('.', ',');
    const low1 = Math.round(rawAae * 0.86);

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
    if (aaeMsReadout) aaeMsReadout.textContent = `${aaeMs} ms kare s\u00FCresi \u00B7 Immediate`;
    if (stdMsReadout) stdMsReadout.textContent = `${stdMs} ms kare s\u00FCresi \u00B7 JVM`;

    if (simAaeFpsEl) simAaeFpsEl.textContent = `${shownAae} FPS`;
    if (simStdFpsEl) simStdFpsEl.textContent = `${shownStd} FPS`;
    if (simAaeMsEl) simAaeMsEl.textContent = `${aaeMs} ms`;
    if (simStdMsEl) simStdMsEl.textContent = `${stdMs} ms`;

    if (statLow1) statLow1.innerHTML = `<span>${low1}</span> FPS`;
    if (statGain) statGain.innerHTML = `<span>${ratioStr}\u00D7</span>`;

    const aaePct = Math.min(100, (rawAae / TRACK_FPS) * 100);
    const stdPct = Math.min(100, (stdVal / TRACK_FPS) * 100);
    if (aaeBar) aaeBar.style.setProperty('--fill', `${aaePct.toFixed(1)}%`);
    if (stdBar) stdBar.style.setProperty('--fill', `${stdPct.toFixed(1)}%`);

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

  if (fpsSlider) {
    fpsSlider.addEventListener('input', (e) => {
      stdTargetFps = Math.max(10, Math.min(TRACK_FPS, Number(e.target.value) || 60));
      renderBenchUI(false);
    });
    renderBenchUI(false);
  }

  // Scenario preset tabs
  document.querySelectorAll('.scenario-tab').forEach((btn) => {
    btn.addEventListener('click', () => {
      const key = btn.getAttribute('data-scenario');
      if (!key || !SCENARIOS[key]) return;
      activeScenario = SCENARIOS[key];
      stdTargetFps = activeScenario.stdFps;
      if (fpsSlider) fpsSlider.value = String(stdTargetFps);

      document.querySelectorAll('.scenario-tab').forEach((b) => {
        const active = b === btn;
        b.classList.toggle('is-active', active);
        b.setAttribute('aria-selected', String(active));
      });
      renderBenchUI(false);
    });
  });

  // Gentle live FPS breathing jitter (Horizon-style)
  if (!REDUCED_MOTION) {
    window.setInterval(() => {
      if (document.hidden) return;
      liveNoise = 1 + (Math.random() * 2 - 1) * 0.018;
      renderBenchUI(true);
    }, 550);
  }

  // Live Split-View Dual-Motion & Frame-Time Sparkline Canvas
  const simViewport = document.getElementById('sim-viewport');
  const simCanvas = document.getElementById('motion-sim-canvas');
  const simDivider = document.getElementById('sim-divider');

  if (simViewport && simCanvas) {
    const sCtx = simCanvas.getContext('2d');
    let splitPct = 0.52;
    let draggingSplit = false;

    function applySplit(clientX) {
      const rect = simViewport.getBoundingClientRect();
      splitPct = Math.max(0.06, Math.min(0.94, (clientX - rect.left) / Math.max(1, rect.width)));
      if (simDivider) simDivider.style.left = `${(splitPct * 100).toFixed(2)}%`;
    }

    simViewport.addEventListener('pointerdown', (e) => {
      draggingSplit = true;
      simViewport.setPointerCapture(e.pointerId);
      applySplit(e.clientX);
    });

    simViewport.addEventListener('pointermove', (e) => {
      if (!draggingSplit) return;
      applySplit(e.clientX);
    });

    const stopSplit = (e) => {
      if (!draggingSplit) return;
      draggingSplit = false;
      try {
        simViewport.releasePointerCapture(e.pointerId);
      } catch {
        // ignore if already released
      }
    };
    simViewport.addEventListener('pointerup', stopSplit);
    simViewport.addEventListener('pointercancel', stopSplit);

    if (sCtx) {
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

      function drawFrame() {
        if (!sw || !sh) return;
        const splitX = sw * splitPct;

        // Left clip: AAE Rust & Vulkan
        sCtx.save();
        sCtx.beginPath();
        sCtx.rect(0, 0, splitX, sh);
        sCtx.clip();
        drawVoxelScene(smoothPhase, true);
        sCtx.restore();

        // Right clip: Standart Java
        sCtx.save();
        sCtx.beginPath();
        sCtx.rect(splitX, 0, sw - splitX, sh);
        sCtx.clip();
        drawVoxelScene(steppedPhase, false);
        sCtx.restore();
      }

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

      function drawIsoCube(cx, cy, s, isAae) {
        const h = s * 0.56;
        const w = s * 0.88;
        // Top face
        sCtx.beginPath();
        sCtx.moveTo(cx, cy - h);
        sCtx.lineTo(cx + w * 0.5, cy - h * 0.45);
        sCtx.lineTo(cx, cy + h * 0.1);
        sCtx.lineTo(cx - w * 0.5, cy - h * 0.45);
        sCtx.closePath();
        sCtx.fillStyle = isAae ? 'rgba(34, 211, 238, 0.48)' : 'rgba(148, 163, 184, 0.28)';
        sCtx.fill();

        // Left face
        sCtx.beginPath();
        sCtx.moveTo(cx - w * 0.5, cy - h * 0.45);
        sCtx.lineTo(cx, cy + h * 0.1);
        sCtx.lineTo(cx, cy + h * 0.85);
        sCtx.lineTo(cx - w * 0.5, cy + h * 0.3);
        sCtx.closePath();
        sCtx.fillStyle = isAae ? 'rgba(124, 58, 237, 0.58)' : 'rgba(100, 116, 139, 0.26)';
        sCtx.fill();

        // Right face
        sCtx.beginPath();
        sCtx.moveTo(cx + w * 0.5, cy - h * 0.45);
        sCtx.lineTo(cx, cy + h * 0.1);
        sCtx.lineTo(cx, cy + h * 0.85);
        sCtx.lineTo(cx + w * 0.5, cy + h * 0.3);
        sCtx.closePath();
        sCtx.fillStyle = isAae ? 'rgba(79, 70, 229, 0.42)' : 'rgba(71, 85, 105, 0.22)';
        sCtx.fill();

        // Crisp wireframe rim
        sCtx.strokeStyle = isAae ? 'rgba(103, 232, 249, 0.78)' : 'rgba(203, 213, 225, 0.34)';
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

        // Atmospheric horizon sky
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

        // Horizon glow band
        const glow = sCtx.createRadialGradient(sw * 0.5, horizonY, 10, sw * 0.5, horizonY, sw * 0.55);
        if (isAae) {
          glow.addColorStop(0, 'rgba(34, 211, 238, 0.22)');
          glow.addColorStop(0.5, 'rgba(139, 92, 246, 0.14)');
          glow.addColorStop(1, 'rgba(0, 0, 0, 0)');
        } else {
          glow.addColorStop(0, 'rgba(245, 158, 11, 0.11)');
          glow.addColorStop(1, 'rgba(0, 0, 0, 0)');
        }
        sCtx.fillStyle = glow;
        sCtx.fillRect(0, 0, sw, horizonY + groundH);

        // Perspective terrain grid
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

        // Gliding 3D isometric voxel cubes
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

        // Bottom Frame-Time Sparkline Area
        const chartTop = sh * 0.74;
        const chartH = sh - chartTop - 12;
        sCtx.fillStyle = 'rgba(6, 8, 15, 0.9)';
        sCtx.fillRect(0, chartTop - 6, sw, sh - chartTop + 6);

        sCtx.strokeStyle = 'rgba(255, 255, 255, 0.08)';
        sCtx.lineWidth = 1;
        sCtx.beginPath();
        sCtx.moveTo(0, chartTop - 6);
        sCtx.lineTo(sw, chartTop - 6);
        sCtx.stroke();

        // 16.6ms (60 FPS) reference line
        const y60 = chartTop + chartH - (16.6 / 52) * chartH;
        sCtx.strokeStyle = 'rgba(255, 255, 255, 0.14)';
        sCtx.setLineDash([4, 4]);
        sCtx.beginPath();
        sCtx.moveTo(0, y60);
        sCtx.lineTo(sw, y60);
        sCtx.stroke();
        sCtx.setLineDash([]);

        sCtx.fillStyle = 'rgba(148, 163, 184, 0.65)';
        sCtx.font = '500 10px "JetBrains Mono", monospace';
        sCtx.fillText('16.6 ms (60 FPS)', 12, y60 - 5);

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

      function tickSim(now) {
        const dt = Math.min(0.05, (now - lastTime) / 1000);
        lastTime = now;

        if (!document.hidden) {
          smoothPhase += dt;

          // Simulate lower FPS + occasional GC micro-stutter on right half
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
            const spike = Math.random() < activeScenario.stutterChance ? activeScenario.stutterMs * (0.65 + Math.random() * 0.5) : 0;
            stdTrace[TRACE_LEN - 1] = Math.min(54, baseStdMs + (Math.random() - 0.5) * 3.2 + spike);
          }

          drawFrame();
        }

        if (!REDUCED_MOTION) {
          simRaf = requestAnimationFrame(tickSim);
        }
      }

      // Render one initial populated trace so even static/reduced-motion looks rich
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
