(() => {
  'use strict';

  const CAPE_URL =
    'https://raw.githubusercontent.com/Abdullaherain0131/AAE-Launcher/main/cosmetics/capes/AAE_Cape.png';
  const DEFAULT_SKIN_URL = 'https://minotar.net/skin/Steve';
  const SNAPSHOT_FILENAME = 'aae-skin-3d.png';
  const AUTO_ROTATE_SPEED = 0.42;

  /* -----------------------------------------------------------
   * Procedural Fallback Textures (Offline / CDN-Failure Safety)
   * --------------------------------------------------------- */
  function createFallbackCapeCanvas() {
    const c = document.createElement('canvas');
    c.width = 64;
    c.height = 32;
    const ctx = c.getContext('2d');
    if (!ctx) return c;

    // Deep obsidian base
    ctx.fillStyle = '#0c1022';
    ctx.fillRect(0, 0, 64, 32);

    // Front face of cape (1..11, 1..17) & Back face (12..22, 1..17)
    const drawFace = (ox, oy) => {
      const grad = ctx.createLinearGradient(ox, oy, ox + 10, oy + 16);
      grad.addColorStop(0, '#1e1b4b');
      grad.addColorStop(0.55, '#3b1d7a');
      grad.addColorStop(1, '#0e7490');
      ctx.fillStyle = grad;
      ctx.fillRect(ox, oy, 10, 16);

      // Crisp cyan rim
      ctx.fillStyle = '#22d3ee';
      ctx.fillRect(ox, oy, 10, 1);
      ctx.fillRect(ox, oy + 15, 10, 1);

      // Stylized geometric diamond emblem
      ctx.fillStyle = '#e0f2fe';
      ctx.fillRect(ox + 4, oy + 4, 2, 2);
      ctx.fillRect(ox + 3, oy + 6, 4, 2);
      ctx.fillRect(ox + 2, oy + 8, 2, 2);
      ctx.fillRect(ox + 6, oy + 8, 2, 2);
      ctx.fillStyle = '#67e8f9';
      ctx.fillRect(ox + 3, oy + 10, 4, 1);
    };

    drawFace(1, 1);
    drawFace(12, 1);
    return c;
  }

  function createFallbackSkinCanvas() {
    const c = document.createElement('canvas');
    c.width = 64;
    c.height = 64;
    const ctx = c.getContext('2d');
    if (!ctx) return c;

    // Base head (8x8 faces at 0..32, 0..16)
    ctx.fillStyle = '#d4a373';
    ctx.fillRect(0, 8, 32, 8);
    ctx.fillRect(8, 0, 16, 8);
    // Hair
    ctx.fillStyle = '#2b211f';
    ctx.fillRect(8, 0, 8, 8);
    ctx.fillRect(0, 8, 32, 3);
    ctx.fillRect(24, 8, 8, 8);
    // Eyes
    ctx.fillStyle = '#ffffff';
    ctx.fillRect(9, 12, 2, 1);
    ctx.fillRect(13, 12, 2, 1);
    ctx.fillStyle = '#38bdf8';
    ctx.fillRect(10, 12, 1, 1);
    ctx.fillRect(13, 12, 1, 1);
    // Torso (16..40, 16..32)
    ctx.fillStyle = '#0e7490';
    ctx.fillRect(16, 16, 24, 16);
    // Arms (40..56, 16..32 & 32..48, 48..64)
    ctx.fillStyle = '#0891b2';
    ctx.fillRect(40, 16, 16, 8);
    ctx.fillRect(32, 48, 16, 8);
    ctx.fillStyle = '#d4a373';
    ctx.fillRect(40, 24, 16, 8);
    ctx.fillRect(32, 56, 16, 8);
    // Legs (0..16, 16..32 & 16..32, 48..64)
    ctx.fillStyle = '#1e293b';
    ctx.fillRect(0, 16, 16, 16);
    ctx.fillRect(16, 48, 16, 16);
    // 2nd Layer Hat visor & Jacket trim (32..64, 0..16 & 16..40, 32..48)
    ctx.fillStyle = '#7c3aed';
    ctx.fillRect(40, 8, 8, 2);
    ctx.fillStyle = '#22d3ee';
    ctx.fillRect(40, 10, 8, 1);
    ctx.fillStyle = '#1e1b4b';
    ctx.fillRect(20, 36, 8, 12);
    ctx.fillStyle = '#22d3ee';
    ctx.fillRect(23, 36, 2, 12);

    return c;
  }

  /* -----------------------------------------------------------
   * Main 3D Skin Viewer Controller
   * --------------------------------------------------------- */
  function bootSkin3D() {
    const canvas = document.getElementById('skin3d-canvas');
    if (!canvas) return;

    const stage = document.getElementById('skin3d-stage');
    const userInput = document.getElementById('skin3d-user');
    const loadBtn = document.getElementById('skin3d-load');
    const dropZone = document.getElementById('skin3d-drop');
    const fileInput = document.getElementById('skin3d-file');
    const capeBtn = document.getElementById('skin3d-cape');
    const elytraBtn = document.getElementById('skin3d-elytra');
    const layer2Btn = document.getElementById('skin3d-layer2');
    const flipBtn = document.getElementById('skin3d-flip');
    const shotBtn = document.getElementById('skin3d-shot');
    const statusEl = document.getElementById('skin3d-status');
    const animBtns = Array.from(document.querySelectorAll('.skin-anim-btn'));

    let viewer = null;
    let isFallback2D = false;
    let capeLoaded = false;
    let capeLoadPromise = null;
    let backEquipmentMode = 'cape'; // 'cape' | 'elytra' | 'none'
    let layer2Enabled = true;
    let currentAnim = 'walk'; // 'walk' | 'run' | 'idle'
    let skinLoadToken = 0;

    // Flip animation state (smoothly rotates playerObject.rotation.y by Math.PI)
    let flipCount = 0;
    let currentFlipY = 0;
    let flipStartY = 0;
    let flipTargetY = 0;
    let flipStartTime = 0;
    let flipRaf = null;
    const FLIP_DURATION_MS = 440;

    // Auto-rotate resume timer after manual drag or flip
    let autoRotateResumeTimer = null;

    // 2D fallback state
    let fallbackRaf = null;
    let fallbackAngle = 0.25;
    let fallbackWalkPhase = 0;
    let fallbackDragging = false;
    let fallbackDragX = 0;
    let fallbackWidth = 460;
    let fallbackHeight = 400;

    // Sizing state (avoid ResizeObserver height loops)
    let lastW = 0;
    let lastH = 0;
    const initialCssHeight = Math.round(canvas.getBoundingClientRect().height || 0);
    const targetBaseHeight =
      initialCssHeight >= 280 && initialCssHeight <= 520 ? initialCssHeight : 400;

    function setStatus(message) {
      if (statusEl) statusEl.textContent = message;
    }

    function setToggleState(btn, active) {
      if (!btn) return;
      btn.classList.toggle('is-active', active);
      btn.classList.toggle('is-on', active);
      btn.setAttribute('aria-pressed', String(active));
    }

    function syncControlStates() {
      setToggleState(capeBtn, backEquipmentMode === 'cape');
      setToggleState(elytraBtn, backEquipmentMode === 'elytra');
      setToggleState(layer2Btn, layer2Enabled);
      setToggleState(flipBtn, flipCount % 2 === 1);

      for (let i = 0; i < animBtns.length; i++) {
        const btn = animBtns[i];
        const anim = btn.getAttribute('data-anim') || 'walk';
        const active = anim === currentAnim;
        btn.classList.toggle('is-active', active);
        btn.setAttribute('aria-pressed', String(active));
      }
    }

    function pauseAutoRotateTemporarily(delayMs) {
      if (!viewer) return;
      viewer.autoRotate = false;
      if (autoRotateResumeTimer) {
        clearTimeout(autoRotateResumeTimer);
      }
      autoRotateResumeTimer = window.setTimeout(() => {
        if (viewer && !viewer.disposed) {
          viewer.autoRotate = true;
        }
      }, delayMs);
    }

    function computeStageSize() {
      const host = stage || canvas.parentElement || canvas;
      const style = window.getComputedStyle(host);
      const padX =
        (parseFloat(style.paddingLeft) || 0) + (parseFloat(style.paddingRight) || 0);
      const innerW = host.clientWidth || host.getBoundingClientRect().width || 460;
      const rawW = Math.round(innerW - padX);
      const w = Math.max(260, rawW);
      const h = w < 380 ? Math.min(targetBaseHeight, 340) : targetBaseHeight;
      return { w, h };
    }

    function resizeViewer() {
      const { w, h } = computeStageSize();
      if (Math.abs(w - lastW) <= 1 && Math.abs(h - lastH) <= 1) return;
      lastW = w;
      lastH = h;

      if (viewer && !viewer.disposed) {
        viewer.setSize(w, h);
        canvas.style.maxWidth = '100%';
      } else if (isFallback2D) {
        const dpr = Math.min(window.devicePixelRatio || 1, 2);
        fallbackWidth = w;
        fallbackHeight = h;
        canvas.width = Math.floor(w * dpr);
        canvas.height = Math.floor(h * dpr);
        canvas.style.width = `${w}px`;
        canvas.style.height = `${h}px`;
        const ctx = canvas.getContext('2d');
        if (ctx) ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
      }
    }

    /* ---------------------------------------------------------
     * 1. Outer Layer (2. Katman: Hat / Jacket / Sleeves / Pants)
     * ------------------------------------------------------- */
    function applyOuterLayer(visible) {
      layer2Enabled = Boolean(visible);
      if (viewer && viewer.playerObject && viewer.playerObject.skin) {
        const skin = viewer.playerObject.skin;
        if (typeof skin.setOuterLayerVisible === 'function') {
          skin.setOuterLayerVisible(layer2Enabled);
        }
        const parts = [
          skin.head,
          skin.body,
          skin.rightArm,
          skin.leftArm,
          skin.rightLeg,
          skin.leftLeg
        ];
        for (let i = 0; i < parts.length; i++) {
          if (parts[i] && parts[i].outerLayer) {
            parts[i].outerLayer.visible = layer2Enabled;
          }
        }
      }
      syncControlStates();
    }

    /* ---------------------------------------------------------
     * 2. Back Equipment (AAE Cape / AAE Elytra / Off)
     * ------------------------------------------------------- */
    async function ensureCapeTextureLoaded(initialMode) {
      if (capeLoaded && viewer && viewer.playerObject && viewer.playerObject.cape && viewer.playerObject.cape.map) {
        return;
      }
      if (!capeLoadPromise) {
        capeLoadPromise = (async () => {
          try {
            await viewer.loadCape(CAPE_URL, { backEquipment: initialMode });
            capeLoaded = true;
          } catch {
            if (!viewer || viewer.disposed) return;
            try {
              viewer.loadCape(createFallbackCapeCanvas(), { backEquipment: initialMode });
              capeLoaded = true;
            } catch {
              // ignore if viewer disposed mid-load
            }
          } finally {
            capeLoadPromise = null;
          }
        })();
      }
      await capeLoadPromise;
    }

    async function applyBackEquipment(mode, silent) {
      backEquipmentMode = mode;
      syncControlStates();

      if (viewer && !viewer.disposed && viewer.playerObject) {
        if (mode === 'none') {
          viewer.playerObject.backEquipment = null;
        } else {
          await ensureCapeTextureLoaded(mode);
          if (viewer && !viewer.disposed && viewer.playerObject) {
            viewer.playerObject.backEquipment =
              backEquipmentMode === 'none' ? null : backEquipmentMode;
          }
        }
      }

      if (!silent) {
        if (mode === 'cape') setStatus('AAE Pelerini aktif.');
        else if (mode === 'elytra') setStatus('AAE Elytra aktif.');
        else setStatus('Pelerin ve Elytra kapalı.');
      }
    }

    /* ---------------------------------------------------------
     * 3. Animations (Walk / Run / Idle) — preserves Flip angle
     * ------------------------------------------------------- */
    function applyAnimation(kind) {
      currentAnim = kind === 'run' || kind === 'idle' ? kind : 'walk';
      syncControlStates();

      if (!viewer || !window.skinview3d) return;
      const savedRotY = viewer.playerObject ? viewer.playerObject.rotation.y : currentFlipY;

      if (currentAnim === 'walk' && window.skinview3d.WalkingAnimation) {
        viewer.animation = new window.skinview3d.WalkingAnimation();
        viewer.animation.speed = 0.85;
      } else if (currentAnim === 'run' && window.skinview3d.RunningAnimation) {
        viewer.animation = new window.skinview3d.RunningAnimation();
        viewer.animation.speed = 1.1;
      } else if (window.skinview3d.IdleAnimation) {
        viewer.animation = new window.skinview3d.IdleAnimation();
        viewer.animation.speed = 1.0;
      }

      // skinview3d resets playerObject.rotation on animation swap; restore flip yaw
      if (viewer.playerObject) {
        viewer.playerObject.rotation.y = savedRotY;
      }
    }

    /* ---------------------------------------------------------
     * 4. Smooth Front / Back Flip (playerObject.rotation.y += PI)
     * ------------------------------------------------------- */
    function triggerFlip() {
      flipCount += 1;
      syncControlStates();
      pauseAutoRotateTemporarily(5000);

      flipStartY = viewer && viewer.playerObject ? viewer.playerObject.rotation.y : currentFlipY;
      flipTargetY = flipCount * Math.PI;
      flipStartTime = performance.now();

      if (flipRaf) cancelAnimationFrame(flipRaf);

      const stepFlip = (now) => {
        const t = Math.min(1, (now - flipStartTime) / FLIP_DURATION_MS);
        const eased = 1 - Math.pow(1 - t, 3);
        currentFlipY = flipStartY + (flipTargetY - flipStartY) * eased;

        if (viewer && viewer.playerObject) {
          viewer.playerObject.rotation.y = currentFlipY;
        }

        if (t < 1) {
          flipRaf = requestAnimationFrame(stepFlip);
        } else {
          currentFlipY = flipTargetY;
          if (viewer && viewer.playerObject) {
            viewer.playerObject.rotation.y = currentFlipY;
          }
          flipRaf = null;
        }
      };

      flipRaf = requestAnimationFrame(stepFlip);
      setStatus(
        flipCount % 2 === 1 ? 'Arka görünüm — pelerin ve elytra tarafı.' : 'Ön görünüm.'
      );
    }

    /* ---------------------------------------------------------
     * 5. Clean PNG Snapshot Download (aae-skin-3d.png)
     * ------------------------------------------------------- */
    function captureSnapshot() {
      try {
        if (viewer && !viewer.disposed) {
          viewer.render();
        }
        const dataUrl = canvas.toDataURL('image/png');
        if (!dataUrl || dataUrl.length < 64) {
          setStatus('Fotoğraf yakalanamadı.');
          return;
        }
        const link = document.createElement('a');
        link.download = SNAPSHOT_FILENAME;
        link.href = dataUrl;
        document.body.appendChild(link);
        link.click();
        link.remove();

        setStatus(`PNG fotoğraf kaydedildi (${SNAPSHOT_FILENAME}).`);
        if (shotBtn) {
          shotBtn.classList.add('is-saved');
          window.setTimeout(() => shotBtn.classList.remove('is-saved'), 1400);
        }
      } catch {
        setStatus('Fotoğraf kaydedilemedi — tarayıcı izinlerini kontrol et.');
      }
    }

    /* ---------------------------------------------------------
     * 6. Username Lookup & Local PNG Skin Upload
     * ------------------------------------------------------- */
    async function loadUsernameSkin() {
      const raw = (userInput ? userInput.value : '').trim().replace(/[^a-zA-Z0-9_]/g, '');
      if (!raw) {
        setStatus('Bir Minecraft kullanıcı adı yaz.');
        if (userInput) userInput.focus();
        return;
      }
      const username = raw.slice(0, 16);
      const token = ++skinLoadToken;
      setStatus(`${username} skini yükleniyor...`);

      const url = `https://minotar.net/skin/${encodeURIComponent(username)}`;
      if (viewer && !viewer.disposed) {
        try {
          await viewer.loadSkin(url, { model: 'auto-detect' });
          if (token !== skinLoadToken) return;
          applyOuterLayer(layer2Enabled);
          setStatus(`${username} skini yüklendi.`);
        } catch {
          if (token !== skinLoadToken) return;
          setStatus(`${username} bulunamadı, mevcut skin korunuyor.`);
        }
      } else {
        setStatus(`${username} seçildi.`);
      }
    }

    function loadLocalSkinFile(file) {
      if (!file) return;
      const isPng =
        file.type === 'image/png' ||
        (typeof file.name === 'string' && /\.png$/i.test(file.name));
      if (!isPng) {
        setStatus('Lütfen geçerli bir .png Minecraft skin dosyası seç.');
        return;
      }

      const token = ++skinLoadToken;
      const reader = new FileReader();
      reader.onload = async () => {
        const dataUrl = String(reader.result || '');
        if (!dataUrl) {
          setStatus('Skin dosyası okunamadı.');
          return;
        }
        if (viewer && !viewer.disposed) {
          try {
            await viewer.loadSkin(dataUrl, { model: 'auto-detect' });
            if (token !== skinLoadToken) return;
            applyOuterLayer(layer2Enabled);
            setStatus(`${file.name} yüklendi.`);
          } catch {
            if (token !== skinLoadToken) return;
            setStatus('Skin dosyası yüklenemedi — 64x64 veya 64x32 PNG kullan.');
          }
        } else {
          setStatus(`${file.name} hazır.`);
        }
      };
      reader.onerror = () => setStatus('Skin dosyası okunamadı.');
      reader.readAsDataURL(file);
    }

    /* ---------------------------------------------------------
     * 7. Clean Canvas 2D Fallback (Offline / No-WebGL Safety)
     * ------------------------------------------------------- */
    function startFallback2D() {
      isFallback2D = true;
      const ctx = canvas.getContext('2d');
      if (!ctx) return;

      resizeViewer();

      canvas.addEventListener('pointerdown', (e) => {
        fallbackDragging = true;
        fallbackDragX = e.clientX;
        try {
          canvas.setPointerCapture(e.pointerId);
        } catch {
          // ignore
        }
      });
      canvas.addEventListener('pointermove', (e) => {
        if (!fallbackDragging) return;
        const dx = e.clientX - fallbackDragX;
        fallbackDragX = e.clientX;
        fallbackAngle += dx * 0.015;
      });
      const stopDrag = (e) => {
        fallbackDragging = false;
        try {
          canvas.releasePointerCapture(e.pointerId);
        } catch {
          // ignore
        }
      };
      canvas.addEventListener('pointerup', stopDrag);
      canvas.addEventListener('pointercancel', stopDrag);

      function drawBackEquip(cx, cy, sx, sway) {
        if (backEquipmentMode === 'cape') {
          const cw = 54 * sx;
          const ch = 104;
          const x = cx - cw * 0.5 + sway * 0.35;
          const y = cy - 34;
          const grad = ctx.createLinearGradient(x, y, x + cw, y + ch);
          grad.addColorStop(0, '#3b1d7a');
          grad.addColorStop(1, '#0e7490');
          ctx.fillStyle = grad;
          ctx.fillRect(x, y, cw, ch);
          ctx.strokeStyle = '#22d3ee';
          ctx.lineWidth = 1.5;
          ctx.strokeRect(x, y, cw, ch);
        } else if (backEquipmentMode === 'elytra') {
          ctx.save();
          ctx.fillStyle = '#312e81';
          ctx.strokeStyle = '#67e8f9';
          ctx.lineWidth = 1.4;
          // Left wing
          ctx.beginPath();
          ctx.moveTo(cx - 4 * sx, cy - 34);
          ctx.lineTo(cx - 44 * sx, cy - 10);
          ctx.lineTo(cx - 34 * sx, cy + 54);
          ctx.lineTo(cx - 6 * sx, cy + 36);
          ctx.closePath();
          ctx.fill();
          ctx.stroke();
          // Right wing
          ctx.beginPath();
          ctx.moveTo(cx + 4 * sx, cy - 34);
          ctx.lineTo(cx + 44 * sx, cy - 10);
          ctx.lineTo(cx + 34 * sx, cy + 54);
          ctx.lineTo(cx + 6 * sx, cy + 36);
          ctx.closePath();
          ctx.fill();
          ctx.stroke();
          ctx.restore();
        }
      }

      function renderFallback() {
        if (!document.hidden) {
          if (!fallbackDragging) {
            fallbackAngle += 0.008;
          }
          fallbackWalkPhase +=
            currentAnim === 'run' ? 0.12 : currentAnim === 'walk' ? 0.065 : 0.015;

          const w = fallbackWidth;
          const h = fallbackHeight;
          ctx.clearRect(0, 0, w, h);

          const totalYaw = fallbackAngle + currentFlipY;
          const cosY = Math.cos(totalYaw);
          const showingBack = cosY < 0;
          const sx = Math.max(0.32, Math.abs(cosY));
          const cx = w * 0.5;
          const cy = h * 0.52;
          const amp = currentAnim === 'run' ? 11 : currentAnim === 'walk' ? 6 : 1.5;
          const sway = Math.sin(fallbackWalkPhase) * amp;

          // Subtle studio floor shadow
          ctx.fillStyle = 'rgba(34, 211, 238, 0.14)';
          ctx.beginPath();
          ctx.ellipse(cx, cy + 114, 58, 12, 0, 0, Math.PI * 2);
          ctx.fill();

          if (!showingBack) {
            drawBackEquip(cx, cy, sx, sway);
          }

          // Legs
          ctx.fillStyle = '#1e293b';
          ctx.fillRect(cx - 22 * sx, cy + 32 - sway * 0.4, 20 * sx, 74);
          ctx.fillRect(cx + 2 * sx, cy + 32 + sway * 0.4, 20 * sx, 74);

          // Torso
          ctx.fillStyle = '#0e7490';
          ctx.fillRect(cx - 24 * sx, cy - 38, 48 * sx, 72);
          if (layer2Enabled) {
            ctx.fillStyle = 'rgba(124, 58, 237, 0.55)';
            ctx.fillRect(cx - 26 * sx, cy - 38, 52 * sx, 72);
            ctx.fillStyle = '#22d3ee';
            ctx.fillRect(cx - 4 * sx, cy - 38, 8 * sx, 72);
          }

          // Arms
          ctx.fillStyle = '#0891b2';
          ctx.fillRect(cx - 42 * sx, cy - 38 + sway, 16 * sx, 66);
          ctx.fillRect(cx + 26 * sx, cy - 38 - sway, 16 * sx, 66);

          // Head
          ctx.fillStyle = '#d4a373';
          ctx.fillRect(cx - 24 * sx, cy - 88, 48 * sx, 48);
          ctx.fillStyle = '#2b211f';
          ctx.fillRect(cx - 24 * sx, cy - 88, 48 * sx, showingBack ? 34 : 14);
          if (!showingBack) {
            ctx.fillStyle = '#0f172a';
            ctx.fillRect(cx - 14 * sx, cy - 66, 8 * sx, 6);
            ctx.fillRect(cx + 6 * sx, cy - 66, 8 * sx, 6);
          }
          if (layer2Enabled) {
            ctx.strokeStyle = '#a78bfa';
            ctx.lineWidth = 2;
            ctx.strokeRect(cx - 26 * sx, cy - 90, 52 * sx, 52);
          }

          if (showingBack) {
            drawBackEquip(cx, cy, sx, sway);
          }
        }
        fallbackRaf = requestAnimationFrame(renderFallback);
      }

      fallbackRaf = requestAnimationFrame(renderFallback);
    }

    /* ---------------------------------------------------------
     * 8. Initialize skinview3d WebGL Viewer
     * ------------------------------------------------------- */
    function initWebGLViewer() {
      if (!window.skinview3d || !window.skinview3d.SkinViewer) {
        return false;
      }

      try {
        const { w, h } = computeStageSize();
        lastW = w;
        lastH = h;

        viewer = new window.skinview3d.SkinViewer({
          canvas,
          width: w,
          height: h,
          preserveDrawingBuffer: true,
          pixelRatio: Math.min(window.devicePixelRatio || 1, 2)
        });
        canvas.style.maxWidth = '100%';

        // Studio framing & crisp sculptural lighting
        viewer.fov = 38;
        viewer.zoom = 0.88;
        viewer.globalLight.intensity = 2.6;
        viewer.cameraLight.intensity = 0.95;
        viewer.cameraLight.position.set(12, 18, 22);

        // Smooth inertial drag rotation & comfortable zoom limits
        viewer.controls.enableDamping = true;
        viewer.controls.dampingFactor = 0.08;
        viewer.controls.rotateSpeed = 0.85;
        viewer.controls.enableZoom = true;
        viewer.controls.zoomSpeed = 0.75;
        viewer.controls.enablePan = false;
        viewer.controls.minDistance = 24;
        viewer.controls.maxDistance = 84;

        // Slight hero 3/4 start angle + gentle continuous turn
        if (viewer.playerWrapper) {
          viewer.playerWrapper.rotation.y = 0.32;
        }
        viewer.autoRotate = true;
        viewer.autoRotateSpeed = AUTO_ROTATE_SPEED;

        // Pause auto-rotate briefly while user drags so inspection feels effortless
        viewer.controls.addEventListener('start', () => {
          if (autoRotateResumeTimer) {
            clearTimeout(autoRotateResumeTimer);
            autoRotateResumeTimer = null;
          }
          if (viewer) viewer.autoRotate = false;
        });
        viewer.controls.addEventListener('end', () => {
          pauseAutoRotateTemporarily(3200);
        });

        applyAnimation('walk');

        // Load default skin safely (never causes unhandled promise rejections offline)
        viewer
          .loadSkin(DEFAULT_SKIN_URL, { model: 'auto-detect' })
          .then(() => {
            applyOuterLayer(layer2Enabled);
          })
          .catch(() => {
            if (!viewer || viewer.disposed) return;
            try {
              viewer.loadSkin(createFallbackSkinCanvas(), { model: 'default' });
              applyOuterLayer(layer2Enabled);
            } catch {
              // ignore
            }
          });

        // Load official AAE Cape
        applyBackEquipment('cape', true);

        return true;
      } catch {
        viewer = null;
        return false;
      }
    }

    /* ---------------------------------------------------------
     * 9. Wire UI Event Listeners
     * ------------------------------------------------------- */
    if (loadBtn) {
      loadBtn.addEventListener('click', () => {
        loadUsernameSkin();
      });
    }

    if (userInput) {
      userInput.addEventListener('keydown', (e) => {
        if (e.key === 'Enter') {
          e.preventDefault();
          loadUsernameSkin();
        }
      });
    }

    if (fileInput) {
      fileInput.addEventListener('change', () => {
        if (fileInput.files && fileInput.files[0]) {
          loadLocalSkinFile(fileInput.files[0]);
          fileInput.value = '';
        }
      });
    }

    if (dropZone) {
      ['dragenter', 'dragover'].forEach((ev) => {
        dropZone.addEventListener(ev, (e) => {
          e.preventDefault();
          dropZone.classList.add('is-dragover');
        });
      });
      ['dragleave', 'drop'].forEach((ev) => {
        dropZone.addEventListener(ev, (e) => {
          e.preventDefault();
          dropZone.classList.remove('is-dragover');
        });
      });
      dropZone.addEventListener('drop', (e) => {
        const file = e.dataTransfer && e.dataTransfer.files ? e.dataTransfer.files[0] : null;
        if (file) loadLocalSkinFile(file);
      });
    }

    animBtns.forEach((btn) => {
      btn.addEventListener('click', () => {
        const kind = btn.getAttribute('data-anim') || 'walk';
        applyAnimation(kind);
      });
    });

    if (capeBtn) {
      capeBtn.addEventListener('click', () => {
        const next = backEquipmentMode === 'cape' ? 'none' : 'cape';
        applyBackEquipment(next, false);
      });
    }

    if (elytraBtn) {
      elytraBtn.addEventListener('click', () => {
        const next = backEquipmentMode === 'elytra' ? 'none' : 'elytra';
        applyBackEquipment(next, false);
      });
    }

    if (layer2Btn) {
      layer2Btn.addEventListener('click', () => {
        applyOuterLayer(!layer2Enabled);
        setStatus(
          layer2Enabled
            ? '2. Katman (şapka ve ceket) açık.'
            : '2. Katman (şapka ve ceket) kapalı.'
        );
      });
    }

    if (flipBtn) {
      flipBtn.addEventListener('click', () => {
        triggerFlip();
      });
    }

    if (shotBtn) {
      shotBtn.addEventListener('click', () => {
        captureSnapshot();
      });
    }

    // Boot WebGL viewer or graceful Canvas 2D fallback
    if (!initWebGLViewer()) {
      startFallback2D();
    }

    syncControlStates();
    setStatus('Hazır — AAE Pelerini ve 2. Katman aktif.');

    // Responsive sizing
    window.addEventListener('resize', resizeViewer, { passive: true });
    if ('ResizeObserver' in window) {
      const ro = new ResizeObserver(resizeViewer);
      ro.observe(stage || canvas.parentElement || canvas);
    }

    // Pause GPU rendering when tab is hidden
    document.addEventListener('visibilitychange', () => {
      if (viewer && !viewer.disposed) {
        viewer.renderPaused = document.hidden;
      }
    });

    // Clean disposal on page unload
    window.addEventListener('beforeunload', () => {
      if (flipRaf) cancelAnimationFrame(flipRaf);
      if (fallbackRaf) cancelAnimationFrame(fallbackRaf);
      if (autoRotateResumeTimer) clearTimeout(autoRotateResumeTimer);
      if (viewer && !viewer.disposed) {
        viewer.dispose();
      }
    });
  }

  if (document.readyState === 'loading') {
    document.addEventListener('DOMContentLoaded', bootSkin3D, { once: true });
  } else {
    bootSkin3D();
  }
})();
