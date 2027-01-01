// ==========================================
// Animated Seasonal Cartoon Login Banner (v2.5.0)
// Matches Desktop FestiveLoginBanner — auto-detects Thai & International festivals
// ==========================================
(function () {
  const THEMES = [
    'newyear',
    'cny',
    'valentine',
    'songkran',
    'halloween',
    'loykrathong',
    'christmas',
    'wardcheer'
  ];

  function detectFestival(now) {
    const m = now.getMonth() + 1;
    const d = now.getDate();
    if ((m === 12 && d >= 27) || (m === 1 && d <= 15)) return 'newyear';
    if ((m === 1 && d >= 16) || (m === 2 && d <= 10)) return 'cny';
    if (m === 2 && d >= 11 && d <= 18) return 'valentine';
    if (m === 4 && d >= 1 && d <= 20) return 'songkran';
    if ((m === 10 && d >= 20) || (m === 11 && d <= 2)) return 'halloween';
    if (m === 11 && d >= 3) return 'loykrathong';
    if (m === 12 && d >= 1 && d <= 26) return 'christmas';
    return 'wardcheer';
  }

  function getNewYearDisplayYear(now) {
    const m = now.getMonth() + 1;
    const d = now.getDate();
    return (m === 12 && d >= 27) ? (now.getFullYear() + 1) : now.getFullYear();
  }

  function getGreeting(theme, now) {
    const yr = getNewYearDisplayYear(now);
    const yrBE = now.getFullYear() + 543;
    switch (theme) {
      case 'newyear': return `🎉 สวัสดีปีใหม่ ${yr}! (Happy New Year ${yr})`;
      case 'cny': return '🧧 ซินเจียยู่อี่ ซินนี้ฮวดไช้! (Happy Chinese New Year)';
      case 'valentine': return '💖 สุขสันต์วันวาเลนไทน์! ส่งต่อความห่วงใยให้ทุกเตียง';
      case 'songkran': return `💦 สุขสันต์วันสงกรานต์ ${yrBE}! ชุ่มฉ่ำใจปลอดภัยทั้งวอร์ด`;
      case 'halloween': return '🎃 Happy Halloween! วอร์ดนี้ไม่มีผี มีแต่พยาบาลใจดี';
      case 'loykrathong': return '🏮 สุขสันต์วันลอยกระทง! ลอยความเหนื่อยล้าไปกับสายน้ำ';
      case 'christmas': return '🎄 Merry Christmas! ขอให้ทุกเวรราบรื่นและอบอุ่นใจ';
      default: return '🏥 ระบบบันทึกผู้ป่วยรายเตียง — สู้ๆ นะครับทีมพยาบาล!';
    }
  }

  function getThemeColors(theme) {
    switch (theme) {
      case 'newyear': return { top: '#0f173e', bottom: '#0f766e', ground: '#115e59' };
      case 'cny': return { top: '#7f1d1d', bottom: '#b91c1c', ground: '#991b1b' };
      case 'valentine': return { top: '#be185d', bottom: '#f472b6', ground: '#db2777' };
      case 'songkran': return { top: '#0284c7', bottom: '#14b8a6', ground: '#0d9488' };
      case 'halloween': return { top: '#2e1065', bottom: '#6d28d9', ground: '#3b0764' };
      case 'loykrathong': return { top: '#0f172a', bottom: '#1e3a8a', ground: '#0e7490' };
      case 'christmas': return { top: '#064e3b', bottom: '#0f766e', ground: '#f1f5f9' };
      default: return { top: '#0f766e', bottom: '#14b8a6', ground: '#0d9488' };
    }
  }

  function getPalette(theme) {
    switch (theme) {
      case 'newyear': return ['#fde047', '#f472b6', '#38bdf8', '#4ade80', '#fb923c'];
      case 'cny': return ['#fde047', '#fbbf24', '#fef08a'];
      case 'valentine': return ['#fb7185', '#f472b6', '#fda4af', '#ffffff'];
      case 'songkran': return ['#bae6fd', '#7dd3fc', '#ffffff', '#fef08a'];
      case 'halloween': return ['#fb923c', '#fde047', '#c4b5fd'];
      case 'loykrathong': return ['#fde047', '#fb923c', '#fef3c7'];
      case 'christmas': return ['#ffffff', '#e0f2fe', '#fef9c3'];
      default: return ['#99f6e4', '#fef08a', '#ffffff', '#fbcfe8'];
    }
  }

  let currentTheme = detectFestival(new Date());
  let reducedMotion = !!(window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches);
  let isPaused = reducedMotion;
  let rafId = null;
  let lastTs = 0;
  let elapsed = 0;
  let particles = [];
  let fireworks = [];

  function initEntities(w, h) {
    particles = [];
    fireworks = [];
    const palette = getPalette(currentTheme);
    const count = (currentTheme === 'christmas' || currentTheme === 'songkran') ? 24 : 18;
    for (let i = 0; i < count; i++) {
      const upward = (currentTheme === 'valentine' || currentTheme === 'loykrathong');
      particles.push({
        x: Math.random() * w,
        y: Math.random() * h,
        vx: (Math.random() - 0.5) * 18,
        vy: upward ? -(14 + Math.random() * 18) : (16 + Math.random() * 24),
        size: 3 + Math.random() * 4,
        phase: Math.random() * Math.PI * 2,
        color: palette[i % palette.length]
      });
    }
    if (currentTheme === 'newyear' || currentTheme === 'cny') {
      for (let i = 0; i < 3; i++) {
        fireworks.push(makeFirework(w, h, i * 0.7));
      }
    }
  }

  function makeFirework(w, h, age) {
    const colors = ['#fde047', '#f472b6', '#38bdf8', '#6ee7b7', '#fb923c'];
    return {
      x: 60 + Math.random() * Math.max(120, w - 130),
      y: 24 + Math.random() * Math.max(24, h * 0.34),
      age: age,
      life: 1.9 + Math.random() * 0.7,
      maxR: 18 + Math.random() * 13,
      color: colors[Math.floor(Math.random() * colors.length)]
    };
  }

  function drawMiniHeart(ctx, cx, cy, size, fill) {
    const r = size * 0.5;
    ctx.save();
    ctx.fillStyle = fill;
    ctx.beginPath();
    ctx.moveTo(cx, cy + r * 0.8);
    ctx.bezierCurveTo(cx - r * 1.4, cy - r * 0.1, cx - r * 0.7, cy - r * 1.15, cx, cy - r * 0.35);
    ctx.bezierCurveTo(cx + r * 0.7, cy - r * 1.15, cx + r * 1.4, cy - r * 0.1, cx, cy + r * 0.8);
    ctx.fill();
    ctx.restore();
  }

  function drawChibiNurse(ctx, x, y, groundY, t) {
    const dist = Math.max(0, groundY - y);
    const shW = Math.max(10, 22 - dist * 0.6);
    ctx.fillStyle = 'rgba(0,0,0,0.25)';
    ctx.beginPath();
    ctx.ellipse(x, groundY, shW * 0.5, 2.5, 0, 0, Math.PI * 2);
    ctx.fill();

    const legSwing = Math.sin(t * 14.4) * 5;
    ctx.strokeStyle = '#334155';
    ctx.lineWidth = 2.5;
    ctx.lineCap = 'round';
    ctx.beginPath();
    ctx.moveTo(x - 3.5, y - 7);
    ctx.lineTo(x - 4.5 - legSwing, y);
    ctx.moveTo(x + 3.5, y - 7);
    ctx.lineTo(x + 4.5 + legSwing, y);
    ctx.stroke();

    // Nurse dress
    ctx.fillStyle = '#ffffff';
    ctx.strokeStyle = '#0f766e';
    ctx.lineWidth = 1.4;
    ctx.beginPath();
    ctx.moveTo(x - 6, y - 19);
    ctx.lineTo(x + 6, y - 19);
    ctx.lineTo(x + 10, y - 6);
    ctx.lineTo(x - 10, y - 6);
    ctx.closePath();
    ctx.fill();
    ctx.stroke();

    // Waving arms + sparkler wand
    const wave = Math.sin(t * 10) * 4;
    ctx.strokeStyle = '#fed7aa';
    ctx.lineWidth = 2.8;
    ctx.beginPath();
    ctx.moveTo(x + 6, y - 16);
    ctx.lineTo(x + 14, y - 21 + wave);
    ctx.moveTo(x - 6, y - 16);
    ctx.lineTo(x - 12, y - 12 - wave * 0.5);
    ctx.stroke();

    ctx.fillStyle = '#fde047';
    ctx.beginPath();
    ctx.arc(x + 16, y - 23 + wave, 3.5, 0, Math.PI * 2);
    ctx.fill();

    // Head
    const hx = x;
    const hy = y - 28;
    ctx.fillStyle = '#452719';
    ctx.beginPath();
    ctx.ellipse(hx, hy, 11.5, 10.5, 0, 0, Math.PI * 2);
    ctx.fill();

    ctx.fillStyle = '#ffe4c8';
    ctx.strokeStyle = '#b47850';
    ctx.lineWidth = 1;
    ctx.beginPath();
    ctx.ellipse(hx, hy + 0.5, 9.5, 9, 0, 0, Math.PI * 2);
    ctx.fill();
    ctx.stroke();

    // Eyes, highlights, cheeks, smile
    ctx.fillStyle = '#1e293b';
    ctx.beginPath();
    ctx.ellipse(hx - 3.2, hy, 1.6, 1.9, 0, 0, Math.PI * 2);
    ctx.ellipse(hx + 3.6, hy, 1.6, 1.9, 0, 0, Math.PI * 2);
    ctx.fill();

    ctx.fillStyle = '#ffffff';
    ctx.beginPath();
    ctx.arc(hx - 3.4, hy - 0.6, 0.7, 0, Math.PI * 2);
    ctx.arc(hx + 3.4, hy - 0.6, 0.7, 0, Math.PI * 2);
    ctx.fill();

    ctx.fillStyle = 'rgba(244,114,182,0.52)';
    ctx.beginPath();
    ctx.ellipse(hx - 5.6, hy + 3.2, 2, 1.1, 0, 0, Math.PI * 2);
    ctx.ellipse(hx + 6, hy + 3.2, 2, 1.1, 0, 0, Math.PI * 2);
    ctx.fill();

    ctx.strokeStyle = '#be185d';
    ctx.lineWidth = 1.3;
    ctx.beginPath();
    ctx.arc(hx, hy + 2.8, 2.5, 0.15 * Math.PI, 0.85 * Math.PI);
    ctx.stroke();

    // Hat (Santa hat on Christmas, Nurse cap with red cross otherwise)
    if (currentTheme === 'christmas') {
      ctx.fillStyle = '#dc2626';
      ctx.beginPath();
      ctx.moveTo(hx - 9, hy - 7);
      ctx.lineTo(hx + 9, hy - 7);
      ctx.lineTo(hx + 2, hy - 19);
      ctx.closePath();
      ctx.fill();
      ctx.fillStyle = '#ffffff';
      ctx.fillRect(hx - 10, hy - 9, 20, 4);
      ctx.beginPath();
      ctx.arc(hx + 2.5, hy - 19, 2.8, 0, Math.PI * 2);
      ctx.fill();
    } else {
      ctx.fillStyle = '#ffffff';
      ctx.strokeStyle = '#94a3b8';
      ctx.lineWidth = 1;
      ctx.beginPath();
      ctx.moveTo(hx - 8.5, hy - 7.5);
      ctx.lineTo(hx - 6, hy - 15.5);
      ctx.lineTo(hx + 6, hy - 15.5);
      ctx.lineTo(hx + 8.5, hy - 7.5);
      ctx.closePath();
      ctx.fill();
      ctx.stroke();
      ctx.strokeStyle = '#dc2626';
      ctx.lineWidth = 2;
      ctx.beginPath();
      ctx.moveTo(hx, hy - 14);
      ctx.lineTo(hx, hy - 9);
      ctx.moveTo(hx - 2.5, hy - 11.5);
      ctx.lineTo(hx + 2.5, hy - 11.5);
      ctx.stroke();
    }
  }

  function drawYearDigit(ctx, digit, x, y, groundY, fill, tiltRad, hasHat, phase) {
    const dist = Math.max(0, groundY - y);
    const shW = Math.max(10, 22 - dist * 0.65);
    ctx.fillStyle = 'rgba(0,0,0,0.22)';
    ctx.beginPath();
    ctx.ellipse(x, groundY, shW * 0.5, 2.5, 0, 0, Math.PI * 2);
    ctx.fill();

    ctx.save();
    ctx.translate(x, y - 16);
    ctx.rotate(tiltRad);

    // Running cartoon feet
    const kick = Math.sin(phase * 1.6) * 4.5;
    ctx.strokeStyle = '#ffffff';
    ctx.lineWidth = 2.3;
    ctx.lineCap = 'round';
    ctx.beginPath();
    ctx.moveTo(-4, 11);
    ctx.lineTo(-6 - kick, 17);
    ctx.moveTo(4, 11);
    ctx.lineTo(6 + kick, 17);
    ctx.stroke();

    // Sticker badge
    ctx.fillStyle = fill;
    ctx.strokeStyle = '#ffffff';
    ctx.lineWidth = 2;
    ctx.beginPath();
    ctx.ellipse(0, 0, 13.5, 14, 0, 0, Math.PI * 2);
    ctx.fill();
    ctx.stroke();

    // Bold digit
    ctx.font = '800 20px "Segoe UI", system-ui, sans-serif';
    ctx.textAlign = 'center';
    ctx.textBaseline = 'middle';
    ctx.fillStyle = '#0f172a';
    ctx.fillText(digit, 0, 1);

    // Peeking cartoon eyes
    ctx.fillStyle = '#ffffff';
    ctx.beginPath();
    ctx.arc(-4, -14.5, 3, 0, Math.PI * 2);
    ctx.arc(4, -14.5, 3, 0, Math.PI * 2);
    ctx.fill();
    ctx.fillStyle = '#0f172a';
    ctx.beginPath();
    ctx.arc(-3.5, -14.2, 1.4, 0, Math.PI * 2);
    ctx.arc(4.5, -14.2, 1.4, 0, Math.PI * 2);
    ctx.fill();

    if (hasHat) {
      ctx.fillStyle = '#ef4444';
      ctx.beginPath();
      ctx.moveTo(-6, -17);
      ctx.lineTo(6, -17);
      ctx.lineTo(-1, -29);
      ctx.closePath();
      ctx.fill();
      ctx.fillStyle = '#fde047';
      ctx.beginPath();
      ctx.arc(-1, -29.5, 2.5, 0, Math.PI * 2);
      ctx.fill();
    }

    ctx.restore();
  }

  function renderFrame(canvas) {
    if (!canvas) return;
    const dpr = Math.min(window.devicePixelRatio || 1, 2);
    const rect = canvas.getBoundingClientRect();
    const w = Math.max(300, Math.round(rect.width || 440));
    const h = Math.max(100, Math.round(rect.height || 126));
    if (canvas.width !== w * dpr || canvas.height !== h * dpr) {
      canvas.width = w * dpr;
      canvas.height = h * dpr;
      initEntities(w, h);
    }

    const ctx = canvas.getContext('2d');
    ctx.save();
    ctx.scale(dpr, dpr);

    // 1. Sky gradient
    const cols = getThemeColors(currentTheme);
    const grad = ctx.createLinearGradient(0, 0, 0, h);
    grad.addColorStop(0, cols.top);
    grad.addColorStop(1, cols.bottom);
    ctx.fillStyle = grad;
    ctx.fillRect(0, 0, w, h);

    // 2. Ambient sky decor
    if (currentTheme === 'newyear' || currentTheme === 'halloween' || currentTheme === 'loykrathong') {
      for (let i = 0; i < 14; i++) {
        const sx = (i * 37 + 19) % Math.max(1, w - 20);
        const sy = 14 + ((i * 23) % 48);
        const alpha = 0.4 + 0.5 * (0.5 + 0.5 * Math.sin(elapsed * 2.1 + i * 1.3));
        ctx.fillStyle = `rgba(254,249,195,${alpha.toFixed(2)})`;
        ctx.beginPath();
        ctx.arc(sx, sy, 1.4, 0, Math.PI * 2);
        ctx.fill();
      }
      const mx = w - 92;
      const my = 26;
      ctx.fillStyle = 'rgba(254,240,138,0.22)';
      ctx.beginPath();
      ctx.arc(mx, my, 15, 0, Math.PI * 2);
      ctx.fill();
      ctx.fillStyle = '#fef08a';
      ctx.beginPath();
      ctx.arc(mx, my, 10, 0, Math.PI * 2);
      ctx.fill();
    } else if (currentTheme === 'cny') {
      [w * 0.66, w * 0.78].forEach((bx, idx) => {
        const sway = Math.sin(elapsed * 2 + idx * 1.5) * 4;
        const lx = bx + sway;
        const ly = 32 + idx * 5;
        ctx.strokeStyle = '#fde047';
        ctx.lineWidth = 1.5;
        ctx.beginPath();
        ctx.moveTo(bx, 0);
        ctx.lineTo(lx, ly);
        ctx.stroke();
        ctx.fillStyle = '#ef4444';
        ctx.beginPath();
        ctx.ellipse(lx, ly + 8, 10, 8.5, 0, 0, Math.PI * 2);
        ctx.fill();
        ctx.stroke();
      });
    } else {
      ctx.fillStyle = 'rgba(255,255,255,0.22)';
      for (let i = 0; i < 3; i++) {
        const cx = ((i * 170 + elapsed * (10 + i * 3)) % (w + 90)) - 45;
        const cy = 22 + (i % 2) * 18;
        ctx.beginPath();
        ctx.ellipse(cx + 16, cy + 6, 17, 7, 0, 0, Math.PI * 2);
        ctx.ellipse(cx + 24, cy + 2, 13, 8, 0, 0, Math.PI * 2);
        ctx.fill();
      }
    }

    // 3. Soft ground hill
    const groundY = h - 22;
    ctx.fillStyle = cols.ground;
    ctx.beginPath();
    ctx.moveTo(0, groundY + 4);
    ctx.bezierCurveTo(w * 0.33, groundY - 6, w * 0.67, groundY + 8, w, groundY + 2);
    ctx.lineTo(w, h);
    ctx.lineTo(0, h);
    ctx.closePath();
    ctx.fill();

    // 4. Fireworks
    fireworks.forEach(fw => {
      const t = fw.age / Math.max(0.01, fw.life);
      if (t < 0 || t > 1) return;
      const r = fw.maxR * Math.sin(t * Math.PI * 0.72);
      const alpha = Math.max(0, Math.min(0.92, 1 - t));
      ctx.save();
      ctx.globalAlpha = alpha;
      ctx.fillStyle = fw.color;
      ctx.strokeStyle = fw.color;
      ctx.lineWidth = 1.2;
      for (let s = 0; s < 10; s++) {
        const ang = (Math.PI * 2 * s / 10) + t * 0.25;
        const dx = fw.x + Math.cos(ang) * r;
        const dy = fw.y + Math.sin(ang) * r + t * t * 6;
        const ix = fw.x + Math.cos(ang) * (r * 0.45);
        const iy = fw.y + Math.sin(ang) * (r * 0.45);
        ctx.beginPath();
        ctx.moveTo(ix, iy);
        ctx.lineTo(dx, dy);
        ctx.stroke();
        ctx.beginPath();
        ctx.arc(dx, dy, 2, 0, Math.PI * 2);
        ctx.fill();
      }
      ctx.restore();
    });

    // 5. Particles
    particles.forEach(p => {
      ctx.save();
      ctx.globalAlpha = 0.8;
      if (currentTheme === 'valentine') {
        drawMiniHeart(ctx, p.x, p.y, p.size * 1.15, p.color);
      } else if (currentTheme === 'newyear') {
        ctx.translate(p.x, p.y);
        ctx.rotate((elapsed * 1.7 + p.phase) % (Math.PI * 2));
        ctx.fillStyle = p.color;
        ctx.fillRect(-p.size * 0.6, -p.size * 0.3, p.size * 1.2, p.size * 0.6);
      } else if (currentTheme === 'loykrathong') {
        ctx.fillStyle = p.color;
        ctx.fillRect(p.x - 3.5, p.y - 4.5, 7, 9);
      } else {
        ctx.fillStyle = p.color;
        ctx.beginPath();
        ctx.arc(p.x, p.y, p.size * 0.5, 0, Math.PI * 2);
        ctx.fill();
      }
      ctx.restore();
    });

    // 6. Running & bouncing characters
    const trackW = w + 120;
    const nurseX = ((elapsed * 42 + 65) % trackW) - 55;
    const nurseBounce = Math.abs(Math.sin(elapsed * 7.2)) * 9;
    drawChibiNurse(ctx, nurseX, groundY + 4 - nurseBounce, groundY + 4, elapsed);

    const now = new Date();
    if (currentTheme === 'newyear' || currentTheme === 'songkran') {
      const yearStr = currentTheme === 'songkran'
        ? String(now.getFullYear() + 543)
        : String(getNewYearDisplayYear(now));
      const dCols = currentTheme === 'songkran'
        ? ['#fde047', '#7dd3fc', '#fb923c', '#f472b6']
        : ['#fde047', '#38bdf8', '#4ade80', '#f472b6'];
      const startX = ((elapsed * 42 + 160) % trackW) - 70;
      for (let i = 0; i < yearStr.length; i++) {
        let dx = startX + i * 31;
        while (dx > w + 35) dx -= trackW;
        while (dx < -45) dx += trackW;
        const phase = elapsed * 8.0 - i * 0.75;
        const hop = Math.abs(Math.sin(phase)) * 11;
        const tilt = Math.sin(phase) * 0.14;
        drawYearDigit(ctx, yearStr[i], dx, groundY + 2 - hop, groundY + 4, dCols[i % dCols.length], tilt, i === 0, phase);
      }
    } else if (currentTheme === 'christmas') {
      const sx = ((elapsed * 32 + 235) % trackW) - 55;
      const hop = Math.abs(Math.sin(elapsed * 5.8)) * 7;
      ctx.fillStyle = '#ffffff';
      ctx.strokeStyle = '#94a3b8';
      ctx.lineWidth = 1.2;
      ctx.beginPath();
      ctx.arc(sx, groundY - 7 - hop, 10, 0, Math.PI * 2);
      ctx.fill(); ctx.stroke();
      ctx.beginPath();
      ctx.arc(sx, groundY - 21 - hop, 7.5, 0, Math.PI * 2);
      ctx.fill(); ctx.stroke();
      ctx.fillStyle = '#dc2626';
      ctx.fillRect(sx - 7.5, groundY - 15 - hop, 15, 3.5);
    } else if (currentTheme === 'halloween') {
      const gx = ((elapsed * 38 + 225) % trackW) - 55;
      const fy = Math.sin(elapsed * 4.5) * 8;
      ctx.fillStyle = 'rgba(255,255,255,0.92)';
      ctx.beginPath();
      ctx.arc(gx, groundY - 18 + fy, 11, Math.PI, 0);
      ctx.lineTo(gx + 11, groundY - 6 + fy);
      ctx.lineTo(gx - 11, groundY - 6 + fy);
      ctx.closePath();
      ctx.fill();
      ctx.fillStyle = '#1e293b';
      ctx.beginPath();
      ctx.arc(gx - 3.5, groundY - 17 + fy, 1.6, 0, Math.PI * 2);
      ctx.arc(gx + 3.5, groundY - 17 + fy, 1.6, 0, Math.PI * 2);
      ctx.fill();
    } else if (currentTheme === 'loykrathong') {
      for (let i = 0; i < 2; i++) {
        const kx = ((elapsed * 22 + 150 + i * 175) % trackW) - 40;
        const bob = Math.sin(elapsed * 3.5 + i * 2) * 2.5;
        ctx.fillStyle = 'rgba(253,224,71,0.32)';
        ctx.beginPath();
        ctx.arc(kx, groundY - 7 + bob, 9, 0, Math.PI * 2);
        ctx.fill();
        ctx.fillStyle = '#16a34a';
        ctx.beginPath();
        ctx.ellipse(kx, groundY + 3 + bob, 14, 5, 0, 0, Math.PI * 2);
        ctx.fill();
        ctx.fillStyle = '#fde047';
        ctx.beginPath();
        ctx.ellipse(kx, groundY - 6 + bob, 2.5, 4.5, 0, 0, Math.PI * 2);
        ctx.fill();
      }
    } else {
      const bx = ((elapsed * 40 + 220) % trackW) - 55;
      const hop = Math.abs(Math.sin(elapsed * 6.5)) * 9;
      drawMiniHeart(ctx, bx, groundY - 12 - hop, 16, currentTheme === 'cny' ? '#ef4444' : '#f43f5e');
    }

    ctx.restore();
  }

  function stepAnimation(ts) {
    const modal = document.getElementById('loginModal');
    const canvas = document.getElementById('festiveLoginCanvas');
    if (!modal || !modal.classList.contains('open') || !canvas || document.hidden) {
      rafId = null;
      return;
    }

    if (!lastTs) lastTs = ts;
    const dt = Math.min(0.05, (ts - lastTs) / 1000);
    lastTs = ts;

    if (!isPaused) {
      elapsed += dt;
      const rect = canvas.getBoundingClientRect();
      const w = Math.max(300, rect.width || 440);
      const h = Math.max(100, rect.height || 126);
      particles.forEach(p => {
        p.x += (p.vx + Math.sin(elapsed * 2.2 + p.phase) * 10) * dt;
        p.y += p.vy * dt;
        if (p.vy > 0 && p.y > h + 8) { p.y = -6; p.x = Math.random() * w; }
        else if (p.vy < 0 && p.y < -10) { p.y = h + 6; p.x = Math.random() * w; }
        if (p.x < -10) p.x = w + 8;
        if (p.x > w + 10) p.x = -8;
      });
      fireworks.forEach((fw, idx) => {
        fw.age += dt;
        if (fw.age >= fw.life) fireworks[idx] = makeFirework(w, h, 0);
      });
    }

    renderFrame(canvas);

    if (!isPaused) {
      rafId = requestAnimationFrame(stepAnimation);
    } else {
      rafId = null;
    }
  }

  function updateGreetingUI() {
    const el = document.getElementById('festiveGreetingLabel');
    if (el) el.textContent = getGreeting(currentTheme, new Date());
    const pauseBtn = document.getElementById('btnFestivePause');
    if (pauseBtn) {
      pauseBtn.innerHTML = isPaused ? '<i class="fa-solid fa-play"></i>' : '<i class="fa-solid fa-pause"></i>';
      pauseBtn.setAttribute('aria-label', isPaused ? 'เล่นภาพเคลื่อนไหวเทศกาล' : 'หยุดภาพเคลื่อนไหวเทศกาล');
      pauseBtn.title = isPaused ? 'เล่นภาพเคลื่อนไหว' : 'หยุดภาพเคลื่อนไหว';
    }
  }

  window.startFestiveLoginBanner = function () {
    const canvas = document.getElementById('festiveLoginCanvas');
    if (!canvas) return;
    updateGreetingUI();
    const rect = canvas.getBoundingClientRect();
    if (particles.length === 0) initEntities(Math.max(300, rect.width || 440), Math.max(100, rect.height || 126));
    renderFrame(canvas);
    if (!isPaused && !rafId) {
      lastTs = 0;
      rafId = requestAnimationFrame(stepAnimation);
    }
  };

  window.stopFestiveLoginBanner = function () {
    if (rafId) {
      cancelAnimationFrame(rafId);
      rafId = null;
    }
  };

  function bindControls() {
    const btnPause = document.getElementById('btnFestivePause');
    const btnSwitch = document.getElementById('btnFestiveSwitch');
    if (btnPause) {
      btnPause.addEventListener('click', () => {
        isPaused = !isPaused;
        updateGreetingUI();
        if (isPaused) {
          window.stopFestiveLoginBanner();
          renderFrame(document.getElementById('festiveLoginCanvas'));
        } else {
          window.startFestiveLoginBanner();
        }
      });
    }
    if (btnSwitch) {
      btnSwitch.addEventListener('click', () => {
        const idx = THEMES.indexOf(currentTheme);
        currentTheme = THEMES[(idx + 1) % THEMES.length];
        const canvas = document.getElementById('festiveLoginCanvas');
        if (canvas) {
          const rect = canvas.getBoundingClientRect();
          initEntities(Math.max(300, rect.width || 440), Math.max(100, rect.height || 126));
        }
        updateGreetingUI();
        renderFrame(canvas);
      });
    }
    document.addEventListener('visibilitychange', () => {
      const modal = document.getElementById('loginModal');
      if (document.hidden) {
        window.stopFestiveLoginBanner();
      } else if (modal && modal.classList.contains('open') && !isPaused) {
        window.startFestiveLoginBanner();
      }
    });
  }

  if (document.readyState === 'loading') {
    document.addEventListener('DOMContentLoaded', bindControls);
  } else {
    bindControls();
  }
})();
