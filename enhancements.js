// ==========================================
// Medical Text Expander Web Portal Enhancements (v2.6.0)
// 1. Visual Bed Status Tags (Row 101 synced)
// 2. Ctrl+K / Cmd+K Spotlight Command Palette (<dialog>)
// 3. Espanso-Style Dynamic Snippet Form Filler (<dialog>)
// 4. Thai Voice Dictation (Web Speech API th-TH)
// 5. 1-Page SBAR Ward Handover Summary & Printable A4 Sheet (<dialog>)
// ==========================================
(function () {
  const BED_TAG_DEFS = [
    { id: 'NPO',    short: '🔴NPO', label: '🔴 NPO',       desc: 'งดน้ำและอาหาร',           cls: 'tag-npo' },
    { id: 'FALL',   short: '🟡Fall',label: '🟡 Fall Risk', desc: 'เสี่ยงพลัดตกหกล้ม',         cls: 'tag-fall' },
    { id: 'POSTOP', short: '🔵Op',  label: '🔵 Post-Op',   desc: 'หลังผ่าตัด',               cls: 'tag-postop' },
    { id: 'DC',     short: '🟢D/C', label: '🟢 D/C วันนี้', desc: 'เตรียมจำหน่ายกลับบ้าน',     cls: 'tag-dc' },
    { id: 'ISO',    short: '🟣Iso', label: '🟣 แยกโรค',    desc: 'เฝ้าระวังติดเชื้อ/แยกโรค',   cls: 'tag-iso' },
    { id: 'LAB',    short: '🟠Lab', label: '🟠 รอ Lab/XR', desc: 'รอผล Lab / X-ray',         cls: 'tag-lab' }
  ];

  window.BED_TAG_DEFS = BED_TAG_DEFS;

  function escHtml(str) {
    return String(str || '')
      .replace(/&/g, '&amp;')
      .replace(/</g, '&lt;')
      .replace(/>/g, '&gt;')
      .replace(/"/g, '&quot;');
  }

  window.renderBedTagBadgesHtml = function (slot, bedNum) {
    if (typeof window.getWardBedTags !== 'function') return '';
    const tags = window.getWardBedTags(slot, bedNum);
    if (!tags || tags.length === 0) return '';
    return `<div class="bed-card-tags">${tags.map(id => {
      const def = BED_TAG_DEFS.find(t => t.id === id);
      return def ? `<span class="bed-tag-pill ${def.cls}" title="${escHtml(def.desc)}">${escHtml(def.label)}</span>` : '';
    }).join('')}</div>`;
  };

  window.renderEditModalTagBar = function (bedNum) {
    const bar = document.getElementById('editModalTagBar');
    if (!bar) return;
    const slot = typeof window.getWardActiveSlot === 'function' ? window.getWardActiveSlot() : 0;
    const activeTags = typeof window.getWardBedTags === 'function' ? window.getWardBedTags(slot, bedNum) : [];
    bar.innerHTML = `<span class="edit-tag-bar-label"><i class="fa-solid fa-tags"></i> แท็กเตียง:</span>` +
      BED_TAG_DEFS.map(def => {
        const isOn = activeTags.includes(def.id);
        return `<button type="button" class="edit-tag-toggle ${def.cls} ${isOn ? 'active' : ''}" data-tag-id="${def.id}" title="${escHtml(def.desc)}">${isOn ? '✓ ' : ''}${escHtml(def.label)}</button>`;
      }).join('');

    bar.querySelectorAll('.edit-tag-toggle').forEach(btn => {
      btn.addEventListener('click', async () => {
        const tagId = btn.dataset.tagId;
        if (typeof window.toggleWardBedTag === 'function') {
          await window.toggleWardBedTag(bedNum, tagId);
          window.renderEditModalTagBar(bedNum);
        }
      });
    });
  };

  // ==========================================
  // 1. Thai Voice-to-Text Dictation (Web Speech API)
  // ==========================================
  let recognition = null;
  let isVoiceRecording = false;

  function setVoiceUi(recording, interimText) {
    const btn = document.getElementById('btnVoiceDictate');
    const banner = document.getElementById('voiceInterimBanner');
    if (btn) {
      btn.classList.toggle('voice-recording', recording);
      btn.innerHTML = recording
        ? '<i class="fa-solid fa-stop"></i> หยุดฟังเสียง'
        : '<i class="fa-solid fa-microphone"></i> พูดเพื่อพิมพ์ (ไทย)';
    }
    if (banner) {
      banner.style.display = recording ? 'flex' : 'none';
      const txtEl = banner.querySelector('.voice-interim-text');
      if (txtEl) {
        txtEl.textContent = interimText
          ? `กำลังฟัง: "${interimText}"`
          : '🎙️ กำลังรับเสียงภาษาไทย... พูดอาการ/บันทึกได้เลย (แตะปุ่มหยุดเมื่อเสร็จ)';
      }
    }
  }

  window.stopVoiceDictation = function () {
    isVoiceRecording = false;
    if (recognition) {
      try { recognition.stop(); } catch {}
    }
    setVoiceUi(false, '');
  };

  function toggleVoiceDictation() {
    if (isVoiceRecording) {
      window.stopVoiceDictation();
      return;
    }
    const SpeechRec = window.SpeechRecognition || window.webkitSpeechRecognition;
    if (!SpeechRec) {
      if (typeof showToast === 'function') {
        showToast('⚠️ เบราว์เซอร์นี้ยังไม่รองรับ Speech Recognition (แนะนำใช้ Chrome / Edge หรือใช้ปุ่มไมโครโฟนบนคีย์บอร์ดมือถือ)', 'warning');
      }
      return;
    }

    try {
      recognition = new SpeechRec();
      recognition.lang = 'th-TH';
      recognition.continuous = true;
      recognition.interimResults = true;

      recognition.onstart = () => {
        isVoiceRecording = true;
        setVoiceUi(true, '');
      };

      recognition.onresult = (event) => {
        let finalChunk = '';
        let interimChunk = '';
        for (let i = event.resultIndex; i < event.results.length; i++) {
          const transcript = event.results[i][0].transcript;
          if (event.results[i].isFinal) {
            finalChunk += transcript;
          } else {
            interimChunk += transcript;
          }
        }
        setVoiceUi(true, interimChunk.trim());

        if (finalChunk.trim()) {
          const area = document.getElementById('noteTextarea');
          if (area) {
            const cur = area.value || '';
            const sep = (cur.length > 0 && !cur.endsWith(' ') && !cur.endsWith('\n')) ? ' ' : '';
            area.value = cur + sep + finalChunk.trim();
            area.dispatchEvent(new Event('input', { bubbles: true }));
            area.scrollTop = area.scrollHeight;
          }
        }
      };

      recognition.onerror = (e) => {
        if (e.error === 'not-allowed') {
          if (typeof showToast === 'function') showToast('❌ กรุณาอนุญาตการใช้ไมโครโฟน (Microphone Permission) ในเบราว์เซอร์', 'error');
        }
        window.stopVoiceDictation();
      };

      recognition.onend = () => {
        isVoiceRecording = false;
        setVoiceUi(false, '');
      };

      recognition.start();
    } catch (err) {
      window.stopVoiceDictation();
      if (typeof showToast === 'function') showToast('❌ ไม่สามารถเริ่มไมโครโฟนได้: ' + err.message, 'error');
    }
  }

  // ==========================================
  // 2. Ctrl+K / Cmd+K Spotlight Command Palette
  // ==========================================
  let cmdEntries = [];
  let cmdSelectedIdx = 0;

  function buildCmdEntries() {
    const list = [];
    const curBed = (typeof activeBedNumber === 'number' && activeBedNumber > 0) ? activeBedNumber : 1;
    const slot = typeof window.getWardActiveSlot === 'function' ? window.getWardActiveSlot() : 0;

    list.push({ icon: '📝', title: 'ฟอร์มกรอกช่องว่างอัตโนมัติ (Dynamic Snippet Form)', sub: 'กรอก V/S, Pain, CMS, แผล หรือเติมช่อง ... จากคลัง 142 เทมเพลต', cat: 'เครื่องมือ', key: 'form espanso snippet vs pain cms ฟอร์ม กรอก', run: () => window.openSnippetFormDialog(null, curBed) });
    list.push({ icon: '📋', title: 'สรุปส่งเวร SBAR ทั้งวอร์ด 1 หน้า (Ward Handover)', sub: 'รวมทุกเตียงที่มีผู้ป่วย + แท็กสถานะ พร้อมคัดลอกและพิมพ์ A4', cat: 'เครื่องมือ', key: 'sbar handover ส่งเวร สรุป เวร ward', run: () => window.openWardHandoverDialog() });
    list.push({ icon: '🩺', title: 'แผนการพยาบาลมาตรฐานสากล NANDA-I, NIC, NOC', sub: 'เลือกข้อวินิจฉัย 34 รายการแยกตามเวร', cat: 'เครื่องมือ', key: 'nic noc nanda แผนการพยาบาล', run: () => { if (typeof openNicNocModal === 'function') openNicNocModal(curBed); } });
    list.push({ icon: '📚', title: 'คลังข้อวินิจฉัยและกิจกรรมการพยาบาล (142 เทมเพลต)', sub: 'เปิดคลัง DAR / คีย์ลัดทั้งหมด', cat: 'เครื่องมือ', key: 'template catalog dar เทมเพลต คลัง', run: () => { const b = document.getElementById('openTemplateLibraryBtn'); if (b) b.click(); } });
    list.push({ icon: '📁', title: 'ศูนย์รวมเอกสาร & แบบฟอร์มประจำวอร์ด', sub: 'เปิดดูหรือดาวน์โหลดเอกสารวอร์ด', cat: 'เครื่องมือ', key: 'docs folder เอกสาร แบบฟอร์ม', run: () => { const b = document.getElementById('openDocsModalBtn'); if (b) b.click(); } });
    list.push({ icon: '📅', title: 'ฟอร์มทำใบนัดชั่วคราว (รพ.ธรรมศาสตร์ฯ)', sub: 'เปิดหน้าสร้างและพิมพ์ใบนัด A4/A5', cat: 'เครื่องมือ', key: 'appointment ใบนัด นัด', run: () => window.open('appointment.html?v=2.2.7', '_blank', 'noopener') });
    list.push({ icon: '🌙', title: 'สลับโหมดมืด / โหมดสว่าง (Dark / Light Mode)', sub: 'ถนอมสายตาช่วงเวรดึก', cat: 'ระบบ', key: 'dark light theme มืด สว่าง ธีม', run: () => { const b = document.getElementById('themeToggleBtn'); if (b) b.click(); } });
    list.push({ icon: '🚪', title: 'ออกจากระบบทันที (Logout)', sub: 'ล็อกหน้าจอเพื่อความปลอดภัยข้อมูลผู้ป่วย', cat: 'ระบบ', key: 'logout exit ออก ออกจากระบบ', run: () => { const b = document.getElementById('btnLogoutUser'); if (b) b.click(); } });

    // Beds
    const beds = typeof window.getWardBedsData === 'function' ? window.getWardBedsData() : [];
    beds.forEach(bed => {
      const bNum = bed.bed_number;
      const tags = typeof window.getWardBedTags === 'function' ? window.getWardBedTags(slot, bNum) : [];
      const tagLabels = tags.map(id => { const d = BED_TAG_DEFS.find(x => x.id === id); return d ? d.label : id; }).join(' ');
      const snippet = (bed.content || '').trim().replace(/\s+/g, ' ').substring(0, 65) || '(เตียงว่าง)';
      list.push({
        icon: '🛏️',
        title: `เตียง ${String(bNum).padStart(2, '0')}${tagLabels ? '  ' + tagLabels : ''}`,
        sub: snippet,
        cat: 'เตียงผู้ป่วย',
        key: `b${bNum} ${bNum} เตียง ${bNum} เตียง${String(bNum).padStart(2, '0')} ${tagLabels} ${tags.join(' ')} ${bed.content || ''}`,
        run: () => { if (typeof openEditModal === 'function') openEditModal(bNum); }
      });
    });

    // Templates
    const tpls = typeof window.getFlatTemplates === 'function' ? window.getFlatTemplates() : [];
    tpls.forEach(t => {
      const hasBlanks = (t.content || '').includes('...');
      list.push({
        icon: hasBlanks ? '📝' : '⚡',
        title: `[${t.shortcut}] ${t.title}`,
        sub: hasBlanks ? 'มีช่องว่าง (...) — กด Enter เพื่อกรอกฟอร์มอัตโนมัติ' : 'กด Enter เพื่อต่อท้ายลงเตียง',
        cat: 'เทมเพลต',
        key: `${t.shortcut} ${t.title} ${t.category || ''}`,
        run: () => {
          if (hasBlanks) {
            window.openSnippetFormDialog(t, curBed);
          } else if (typeof window.appendTextToBedWeb === 'function') {
            window.appendTextToBedWeb(curBed, t.content || '');
          }
        }
      });
    });

    return list;
  }

  function renderCmdResults(query) {
    const listEl = document.getElementById('cmdPaletteList');
    if (!listEl) return;
    const all = buildCmdEntries();
    const q = (query || '').trim().toLowerCase();

    if (!q) {
      cmdEntries = all.filter(x => x.cat !== 'เทมเพลต').slice(0, 30);
    } else {
      const tokens = q.split(/\s+/).filter(Boolean);
      cmdEntries = all.filter(item => {
        const hay = (item.title + ' ' + item.sub + ' ' + item.key).toLowerCase();
        return tokens.every(tok => hay.includes(tok));
      }).slice(0, 50);
    }

    cmdSelectedIdx = 0;
    listEl.innerHTML = '';
    if (cmdEntries.length === 0) {
      listEl.innerHTML = '<div style="padding:20px; text-align:center; color:var(--text-muted);">ไม่พบคำสั่ง เตียง หรือเทมเพลตที่ตรงกัน</div>';
      return;
    }

    const frag = document.createDocumentFragment();
    cmdEntries.forEach((item, idx) => {
      const row = document.createElement('button');
      row.type = 'button';
      row.className = `cmd-item ${idx === 0 ? 'active' : ''}`;
      row.innerHTML = `
        <span class="cmd-item-icon">${item.icon}</span>
        <span class="cmd-item-main">
          <span class="cmd-item-title">${escHtml(item.title)}</span>
          <span class="cmd-item-sub">${escHtml(item.sub)}</span>
        </span>
        <span class="cmd-item-cat">${escHtml(item.cat)}</span>
      `;
      row.addEventListener('click', () => executeCmdEntry(idx));
      frag.appendChild(row);
    });
    listEl.appendChild(frag);
  }

  function updateCmdSelection(newIdx) {
    const listEl = document.getElementById('cmdPaletteList');
    if (!listEl || cmdEntries.length === 0) return;
    cmdSelectedIdx = Math.max(0, Math.min(cmdEntries.length - 1, newIdx));
    const items = listEl.querySelectorAll('.cmd-item');
    items.forEach((el, idx) => el.classList.toggle('active', idx === cmdSelectedIdx));
    if (items[cmdSelectedIdx]) items[cmdSelectedIdx].scrollIntoView({ block: 'nearest' });
  }

  function executeCmdEntry(idx) {
    const entry = cmdEntries[idx];
    const dlg = document.getElementById('commandPaletteDialog');
    if (dlg && dlg.open) dlg.close();
    if (entry && typeof entry.run === 'function') entry.run();
  }

  window.openCommandPaletteDialog = function () {
    const dlg = document.getElementById('commandPaletteDialog');
    if (!dlg) return;
    const inp = document.getElementById('cmdPaletteInput');
    if (inp) inp.value = '';
    renderCmdResults('');
    if (!dlg.open && typeof dlg.showModal === 'function') dlg.showModal();
    if (inp) setTimeout(() => inp.focus(), 40);
  };

  // ==========================================
  // 3. Espanso-Style Dynamic Snippet Form Filler
  // ==========================================
  let snippetTab = 'quick';
  let activeTplObj = null;
  let activeBlankMatches = [];

  function nowThaiStamp() {
    const d = new Date();
    const p = n => String(n).padStart(2, '0');
    return `${p(d.getDate())}/${p(d.getMonth() + 1)}/${d.getFullYear() + 543} ${p(d.getHours())}:${p(d.getMinutes())} น.`;
  }

  function populateSnippetBedSelect(defaultBed) {
    const sel = document.getElementById('snippetTargetBedSelect');
    if (!sel) return;
    const maxBeds = typeof window.getWardTotalBeds === 'function' ? window.getWardTotalBeds() : 30;
    sel.innerHTML = '';
    for (let i = 1; i <= maxBeds; i++) {
      const opt = document.createElement('option');
      opt.value = String(i);
      opt.textContent = `เตียง ${String(i).padStart(2, '0')}`;
      sel.appendChild(opt);
    }
    const target = Math.max(1, Math.min(maxBeds, defaultBed || 1));
    sel.value = String(target);
  }

  function renderQuickFormInputs(formKey) {
    const wrap = document.getElementById('snippetFieldsContainer');
    if (!wrap) return;
    const schemas = {
      vs: [
        { id: 'T', label: 'อุณหภูมิ T (°C)', val: '36.8' },
        { id: 'BP', label: 'ความดันโลหิต BP (mmHg)', val: '120/80' },
        { id: 'PR', label: 'ชีพจร PR (/min)', val: '80' },
        { id: 'RR', label: 'การหายใจ RR (/min)', val: '20' },
        { id: 'SpO2', label: 'SpO2 (%)', val: '99' },
        { id: 'O2', label: 'การให้ออกซิเจน', opts: ['Room air', 'O2 cannula 2 LPM', 'O2 cannula 3 LPM', 'O2 cannula 5 LPM', 'O2 mask with bag 10 LPM'] },
        { id: 'Conscious', label: 'ระดับความรู้สึกตัว', opts: ['รู้สึกตัวดี ถามตอบรู้เรื่อง (Alert)', 'ซึมเล็กน้อย ปลุกตื่น (Drowsy)', 'สับสนเป็นพักๆ'] }
      ],
      pain: [
        { id: 'Site', label: 'ตำแหน่งที่ปวด', val: 'แผลผ่าตัดเข่าขวา' },
        { id: 'Score', label: 'Pain Score (/10)', opts: ['3', '4', '5', '6', '7', '8', '9', '10'], defIdx: 3 },
        { id: 'Med', label: 'ยาบรรเทาปวดที่ให้', opts: ['Morphine 3 mg IV', 'Tramadol 50 mg IV', 'Paracetamol (500) 1 tab oral', 'Parecoxib 40 mg IV', 'ไม่ได้ให้ยา (ดูแลแบบไม่ใช้ยา)'] },
        { id: 'ReScore', label: 'Pain Score หลังให้ยา 30 นาที (เว้นว่างไว้เติมทีหลังได้)', val: '' }
      ],
      cms: [
        { id: 'Limb', label: 'รยางค์ที่ประเมิน', opts: ['ขาขวา', 'ขาซ้าย', 'แขนขวา', 'แขนซ้าย'] },
        { id: 'ColorTemp', label: 'สีผิวและอุณหภูมิปลายนิ้ว', opts: ['ปลายนิ้วอุ่น สีชมพูดี', 'ปลายนิ้วเย็นเล็กน้อย สีชมพู', 'ปลายนิ้วซีด/เขียวคล้ำ (ผิดปกติ)'] },
        { id: 'CRT', label: 'Capillary Refill Time (CRT)', opts: ['< 2 วินาที', '2-3 วินาที', '> 3 วินาที (ช้าผิดปกติ)'] },
        { id: 'Pulse', label: 'ชีพจรส่วนปลาย', opts: ['คลำได้ชัดเจน (2+)', 'คลำได้เบา (1+)', 'คลำไม่ได้ (0) — รายงานแพทย์'] },
        { id: 'MotionSens', label: 'การขยับและความรู้สึก', opts: ['กระดิกนิ้วได้ดี รับความรู้สึกปกติ ไม่มีชา', 'ขยับได้เล็กน้อยเนื่องจากปวดตึง ไม่มีชา', 'มีอาการชาปลายนิ้ว — รายงานแพทย์'] }
      ],
      wound: [
        { id: 'WoundSite', label: 'ตำแหน่งแผลผ่าตัด', val: 'แผลผ่าตัดเข่าขวา' },
        { id: 'Dressing', label: 'สภาพผ้าปิดแผล (สังเกตและประเมิน)', opts: ['ผ้าปิดแผลสะอาด แห้ง แนบสนิท ไม่มีเลือด/สารคัดหลั่งซึม', 'มีเลือดเก่าซึมเปื้อนเล็กน้อย ไม่ขยายวง', 'มีเลือดสดซึมชุ่ม — รายงานแพทย์'] },
        { id: 'DrainType', label: 'ชนิดสายระบาย', opts: ['Redivac drain', 'Hemovac drain', 'Jackson-Pratt drain', 'ไม่มีสายระบาย'] },
        { id: 'DrainVol', label: 'ปริมาณสารคัดหลั่ง (ml)', val: '' },
        { id: 'DrainColor', label: 'สี/ลักษณะสารคัดหลั่ง', opts: ['serosanguinous', 'sanguinous', 'serous', 'ไม่มี'] }
      ]
    };

    const fields = schemas[formKey] || schemas.vs;
    wrap.innerHTML = fields.map(f => {
      if (f.opts) {
        const optsHtml = f.opts.map((o, idx) => `<option value="${escHtml(o)}" ${(f.defIdx || 0) === idx ? 'selected' : ''}>${escHtml(o)}</option>`).join('');
        return `<div class="dyn-field"><label>${escHtml(f.label)}</label><select class="doc-form-input dyn-input" data-key="${f.id}">${optsHtml}</select></div>`;
      }
      return `<div class="dyn-field"><label>${escHtml(f.label)}</label><input type="text" class="doc-form-input dyn-input" data-key="${f.id}" value="${escHtml(f.val || '')}"></div>`;
    }).join('');

    wrap.querySelectorAll('.dyn-input').forEach(el => {
      el.addEventListener('input', updateSnippetPreview);
      el.addEventListener('change', updateSnippetPreview);
    });
    updateSnippetPreview();
  }

  function renderTemplateBlankInputs(tpl) {
    activeTplObj = tpl;
    activeBlankMatches = [];
    const wrap = document.getElementById('snippetFieldsContainer');
    if (!wrap) return;
    const content = (tpl && tpl.content) ? tpl.content : '';
    const re = /\.{3,}|…/g;
    let m;
    while ((m = re.exec(content)) !== null) {
      const start = Math.max(0, m.index - 28);
      let before = content.substring(start, m.index);
      const nl = before.lastIndexOf('\n');
      if (nl >= 0) before = before.substring(nl + 1);
      let after = content.substring(m.index + m[0].length, Math.min(content.length, m.index + m[0].length + 14));
      const nl2 = after.search(/[\r\n,]/);
      if (nl2 >= 0) after = after.substring(0, nl2);
      activeBlankMatches.push({
        index: m.index,
        len: m[0].length,
        label: `ช่องที่ ${activeBlankMatches.length + 1}: ${before.trim()} [___] ${after.trim()}`
      });
    }

    if (activeBlankMatches.length === 0) {
      wrap.innerHTML = '<div style="padding:12px; color:#0f766e; font-weight:600;">✅ เทมเพลตนี้ไม่มีช่องว่าง (...) พร้อมต่อท้ายลงเตียงได้ทันที</div>';
    } else {
      wrap.innerHTML = activeBlankMatches.map((b, idx) =>
        `<div class="dyn-field"><label>${escHtml(b.label)}</label><input type="text" class="doc-form-input dyn-blank-input" data-idx="${idx}" placeholder="กรอกค่าจริง (เว้นว่างจะคง ...)"></div>`
      ).join('');
      wrap.querySelectorAll('.dyn-blank-input').forEach(el => el.addEventListener('input', updateSnippetPreview));
    }
    updateSnippetPreview();
  }

  function updateSnippetPreview() {
    const prev = document.getElementById('snippetPreviewText');
    if (!prev) return;

    if (snippetTab === 'quick') {
      const formKey = document.getElementById('snippetQuickSelect')?.value || 'vs';
      const vals = {};
      document.querySelectorAll('#snippetFieldsContainer .dyn-input').forEach(el => {
        vals[el.dataset.key] = (el.value || '').trim();
      });
      const v = (k, fb = '...') => vals[k] || fb;
      const ts = nowThaiStamp();

      if (formKey === 'vs') {
        prev.value = `[${ts}] V/S: T ${v('T')} °C, BP ${v('BP')} mmHg, PR ${v('PR')} /min, RR ${v('RR')} /min, SpO2 ${v('SpO2')}% (${v('O2')}) | ${v('Conscious')}`;
      } else if (formKey === 'pain') {
        prev.value =
          `Focus: ปวด${v('Site')}เนื่องจากเนื้อเยื่อได้รับบาดเจ็บ\n` +
          `Goal: ผู้ป่วยสุขสบายขึ้น ระดับความปวดลดลง Pain score <= 3/10 และพักผ่อนได้\n` +
          `Data: [${ts}] ผู้ป่วยบ่นปวดบริเวณ${v('Site')} Pain score = ${v('Score')}/10\n` +
          `Action:\n- ประเมินตำแหน่ง ลักษณะ และระดับความรุนแรงของความปวด\n- ดูแลให้ยาบรรเทาปวด ${v('Med')} ตามแผนการรักษา และเฝ้าระวังผลข้างเคียง\n- จัดท่านอนให้ผ่อนคลาย หนุนหมอนรองรับ และแนะนำเทคนิคหายใจลึกๆ\n` +
          `Response: หลังให้การพยาบาลและให้ยาบรรเทาปวด 30 นาที อาการปวดทุเลาลง Pain score เหลือ ${v('ReScore')}/10 สีหน้าผ่อนคลาย พักผ่อนได้ ไม่พบผลข้างเคียงจากยา`;
      } else if (formKey === 'cms') {
        prev.value =
          `Focus: เฝ้าระวังภาวะการไหลเวียนเลือดและประสาทส่วนปลายผิดปกติ (CMS Check)\n` +
          `Goal: การไหลเวียนเลือดและประสาทส่วนปลายปกติ ไม่เกิดภาวะ Compartment syndrome\n` +
          `Data: [${ts}] ประเมิน CMS รยางค์${v('Limb')}: ${v('ColorTemp')}, CRT ${v('CRT')}, ชีพจรส่วนปลาย${v('Pulse')}, ${v('MotionSens')}\n` +
          `Action:\n- ประเมินอาการ 5Ps (Pain, Pallor, Pulselessness, Paresthesia, Paralysis) และ CRT\n- จัดยก${v('Limb')}สูงระดับหัวใจด้วยหมอนหนุนเพื่อลดบวม และกระตุ้นขยับปลายนิ้ว\n` +
          `Response: การไหลเวียนโลหิตและประสาทส่วนปลาย${v('Limb')}ปกติ (${v('ColorTemp')}, CRT ${v('CRT')}, ชีพจร${v('Pulse')}, ${v('MotionSens')}) ไม่พบภาวะ Compartment syndrome`;
      } else {
        const hasDrain = v('DrainType') !== 'ไม่มีสายระบาย';
        const dData = hasDrain ? `, มีสายระบาย ${v('DrainType')} ออก ${v('DrainVol')} ml ลักษณะ ${v('DrainColor')}` : '';
        const dAct = hasDrain ? '\n- ตรวจระบบสุญญากาศของสายระบายและบันทึกปริมาณ สี ลักษณะสารคัดหลั่ง ดูแลไม่ให้สายหักพับงอ' : '';
        const dResp = hasDrain ? ` สายระบาย ${v('DrainType')} ไหลสะดวก มีสารคัดหลั่งออก ${v('DrainVol')} ml ลักษณะ ${v('DrainColor')}` : '';
        prev.value =
          `Focus: เฝ้าระวังการติดเชื้อและภาวะแทรกซ้อนบริเวณแผลผ่าตัด\n` +
          `Goal: แผลผ่าตัดแห้งสะอาด ไม่มีเลือดซึมผิดปกติ และไม่เกิดการติดเชื้อ\n` +
          `Data: [${ts}] ${v('WoundSite')}: ${v('Dressing')}${dData}\n` +
          `Action:\n- สังเกตและประเมินสภาพผ้าปิดแผลและบริเวณรอบแผลผ่าตัด (เลือด/สารคัดหลั่งซึม อาการปวด บวม แดง ร้อน) และรายงานแพทย์เมื่อพบความผิดปกติ\n- แนะนำผู้ป่วยระวังไม่ให้ผ้าปิดแผลเปียกน้ำและไม่แกะเกาผ้าปิดแผล${dAct}\n` +
          `Response: ผ้าปิดแผล${v('WoundSite')}เรียบร้อยดี (${v('Dressing')}) ไม่พบสัญญาณการติดเชื้อ${dResp}`;
      }
    } else if (activeTplObj) {
      const content = activeTplObj.content || '';
      if (activeBlankMatches.length === 0) {
        prev.value = content;
        return;
      }
      const inputs = document.querySelectorAll('#snippetFieldsContainer .dyn-blank-input');
      let out = '';
      let cur = 0;
      activeBlankMatches.forEach((b, idx) => {
        out += content.substring(cur, b.index);
        const val = (inputs[idx] && inputs[idx].value.trim()) ? inputs[idx].value.trim() : '...';
        out += val;
        cur = b.index + b.len;
      });
      out += content.substring(cur);
      prev.value = out;
    }
  }

  function populateTemplateSelect(filter) {
    const sel = document.getElementById('snippetTemplateSelect');
    if (!sel) return;
    const all = typeof window.getFlatTemplates === 'function' ? window.getFlatTemplates() : [];
    const q = (filter || '').trim().toLowerCase();
    const list = all.filter(t => !q || `${t.shortcut} ${t.title} ${t.category || ''}`.toLowerCase().includes(q));
    sel.innerHTML = list.map((t, i) => {
      const blanks = ((t.content || '').match(/\.{3,}|…/g) || []).length;
      return `<option value="${escHtml(t.shortcut)}">[${escHtml(t.shortcut)}] ${escHtml(t.title)} (${blanks} ช่องว่าง)</option>`;
    }).join('');
    if (list.length > 0) {
      renderTemplateBlankInputs(list[0]);
    }
  }

  window.openSnippetFormDialog = function (preselectTpl = null, defaultBed = null) {
    const dlg = document.getElementById('snippetFormDialog');
    if (!dlg) return;
    const target = defaultBed || (typeof activeBedNumber === 'number' && activeBedNumber > 0 ? activeBedNumber : 1);
    populateSnippetBedSelect(target);

    if (preselectTpl) {
      switchSnippetTab('template');
      populateTemplateSelect('');
      const sel = document.getElementById('snippetTemplateSelect');
      if (sel && preselectTpl.shortcut) sel.value = preselectTpl.shortcut;
      renderTemplateBlankInputs(preselectTpl);
    } else {
      switchSnippetTab('quick');
    }

    if (!dlg.open && typeof dlg.showModal === 'function') dlg.showModal();
  };

  function switchSnippetTab(tab) {
    snippetTab = tab;
    const quickBar = document.getElementById('snippetQuickBar');
    const tplBar = document.getElementById('snippetTemplateBar');
    const btnQ = document.getElementById('btnSnippetTabQuick');
    const btnT = document.getElementById('btnSnippetTabTemplate');
    if (quickBar) quickBar.style.display = tab === 'quick' ? 'block' : 'none';
    if (tplBar) tplBar.style.display = tab === 'template' ? 'flex' : 'none';
    if (btnQ) btnQ.classList.toggle('active', tab === 'quick');
    if (btnT) btnT.classList.toggle('active', tab === 'template');

    if (tab === 'quick') {
      renderQuickFormInputs(document.getElementById('snippetQuickSelect')?.value || 'vs');
    } else {
      populateTemplateSelect(document.getElementById('snippetTemplateSearch')?.value || '');
    }
  }

  // ==========================================
  // 4. 1-Page SBAR Ward Handover Summary
  // ==========================================
  function getShiftThaiLabel() {
    const h = new Date().getHours();
    if (h >= 8 && h < 16) return '☀️ เวรเช้า (08:00-16:00)';
    if (h >= 16) return '⛅ เวรบ่าย (16:00-24:00)';
    return '🌙 เวรดึก (24:00-08:00)';
  }

  function rebuildHandoverSummary() {
    const beds = typeof window.getWardBedsData === 'function' ? window.getWardBedsData() : [];
    const slot = typeof window.getWardActiveSlot === 'function' ? window.getWardActiveSlot() : 0;
    const checkedNums = Array.from(document.querySelectorAll('#handoverBedChecklist input[type="checkbox"]:checked'))
      .map(cb => parseInt(cb.value, 10));

    const lines = [];
    lines.push('======================================================');
    lines.push('📋 สรุปส่งเวรประจำหอผู้ป่วย (WARD SHIFT HANDOVER / SBAR)');
    lines.push(`วันที่: ${nowThaiStamp()}  |  ${getShiftThaiLabel()}`);
    lines.push(`จำนวนเตียงที่เลือก: ${checkedNums.length} เตียง`);
    lines.push('======================================================\n');

    checkedNums.forEach(bNum => {
      const bed = beds.find(b => b.bed_number === bNum);
      const tags = typeof window.getWardBedTags === 'function' ? window.getWardBedTags(slot, bNum) : [];
      const tagStr = tags.map(id => { const d = BED_TAG_DEFS.find(x => x.id === id); return d ? d.label : id; }).join(' ');
      const note = (bed && bed.content) ? bed.content.trim() : '(ไม่มีบันทึกข้อความ)';
      lines.push(`▶ [เตียง ${String(bNum).padStart(2, '0')}]${tagStr ? '  ' + tagStr : ''}`);
      lines.push(note);
      lines.push('------------------------------------------------------');
    });

    const ta = document.getElementById('handoverSummaryText');
    if (ta) ta.value = lines.join('\n');
  }

  function populateHandoverList(tagFilter) {
    const beds = typeof window.getWardBedsData === 'function' ? window.getWardBedsData() : [];
    const slot = typeof window.getWardActiveSlot === 'function' ? window.getWardActiveSlot() : 0;
    const total = typeof window.getWardTotalBeds === 'function' ? window.getWardTotalBeds() : 30;
    const listEl = document.getElementById('handoverBedChecklist');
    const statsEl = document.getElementById('handoverStatsLine');
    if (!listEl) return;

    let occ = 0, npo = 0, postop = 0, fall = 0, dc = 0;
    const rows = [];
    beds.forEach(bed => {
      const hasNote = !!(bed.content && bed.content.trim());
      const tags = typeof window.getWardBedTags === 'function' ? window.getWardBedTags(slot, bed.bed_number) : [];
      if (!hasNote && tags.length === 0) return;
      occ++;
      if (tags.includes('NPO')) npo++;
      if (tags.includes('POSTOP')) postop++;
      if (tags.includes('FALL')) fall++;
      if (tags.includes('DC')) dc++;
      if (tagFilter && !tags.includes(tagFilter)) return;
      const shortTags = tags.map(id => { const d = BED_TAG_DEFS.find(x => x.id === id); return d ? d.short : id; }).join(' ');
      rows.push(`<label class="handover-bed-chk"><input type="checkbox" value="${bed.bed_number}" checked> <span>เตียง ${String(bed.bed_number).padStart(2, '0')} ${escHtml(shortTags)}</span></label>`);
    });

    if (statsEl) {
      statsEl.textContent = `มีผู้ป่วย ${occ}/${total} เตียง • 🔴 NPO: ${npo} • 🔵 Post-Op: ${postop} • 🟡 Fall: ${fall} • 🟢 D/C: ${dc} • ${getShiftThaiLabel()}`;
    }
    listEl.innerHTML = rows.length ? rows.join('') : '<div style="padding:14px; color:var(--text-muted); font-size:0.85rem;">ไม่พบเตียงที่มีข้อมูลตามเงื่อนไข</div>';
    listEl.querySelectorAll('input[type="checkbox"]').forEach(cb => cb.addEventListener('change', rebuildHandoverSummary));
    rebuildHandoverSummary();
  }

  function printHandoverA4() {
    const beds = typeof window.getWardBedsData === 'function' ? window.getWardBedsData() : [];
    const slot = typeof window.getWardActiveSlot === 'function' ? window.getWardActiveSlot() : 0;
    const checkedNums = Array.from(document.querySelectorAll('#handoverBedChecklist input[type="checkbox"]:checked'))
      .map(cb => parseInt(cb.value, 10));

    const trHtml = checkedNums.map(bNum => {
      const bed = beds.find(b => b.bed_number === bNum);
      const tags = typeof window.getWardBedTags === 'function' ? window.getWardBedTags(slot, bNum) : [];
      const tagStr = tags.map(id => { const d = BED_TAG_DEFS.find(x => x.id === id); return d ? d.label : id; }).join(' ');
      const note = (bed && bed.content) ? bed.content.trim() : '';
      return `<tr><td class="bed">เตียง ${String(bNum).padStart(2, '0')}${tagStr ? `<div class="tag">${escHtml(tagStr)}</div>` : ''}</td><td class="note">${escHtml(note)}</td></tr>`;
    }).join('');

    const w = window.open('', '_blank');
    if (!w) {
      if (typeof showToast === 'function') showToast('⚠️ กรุณาอนุญาต Pop-up เพื่อพิมพ์ใบสรุปส่งเวร A4', 'warning');
      return;
    }
    w.document.write(`<!DOCTYPE html><html lang="th"><head><meta charset="UTF-8"><title>ใบสรุปส่งเวรหอผู้ป่วย</title><style>
      @page{size:A4;margin:12mm;} body{font-family:'Sarabun','Noto Sans Thai',sans-serif;font-size:13px;color:#0f172a;margin:0;}
      .hdr{display:flex;justify-content:space-between;align-items:flex-end;border-bottom:2px solid #0f766e;padding-bottom:8px;margin-bottom:10px;}
      h1{margin:0;font-size:18px;color:#0f766e;} table{width:100%;border-collapse:collapse;}
      th,td{border:1px solid #cbd5e1;padding:6px 8px;vertical-align:top;text-align:left;} th{background:#f1f5f9;}
      .bed{font-weight:800;color:#0f766e;white-space:nowrap;width:90px;} .tag{font-size:11px;margin-top:4px;background:#e2e8f0;padding:2px 5px;border-radius:4px;}
      .note{white-space:pre-wrap;line-height:1.45;} @media print{.no-print{display:none;}}
    </style></head><body>
      <div class="no-print" style="margin-bottom:10px;"><button onclick="window.print()" style="padding:8px 16px;background:#0f766e;color:#fff;border:none;border-radius:6px;font-weight:700;cursor:pointer;">🖨️ พิมพ์ / บันทึก PDF</button></div>
      <div class="hdr"><div><h1>📋 ใบสรุปส่งเวรประจำหอผู้ป่วย (Ward SBAR Handover)</h1><div>${escHtml(nowThaiStamp())} • ${escHtml(getShiftThaiLabel())}</div></div><div>จำนวน ${checkedNums.length} เตียง</div></div>
      <table><thead><tr><th>เตียง / แท็ก</th><th>ข้อมูลผู้ป่วย / แผนการพยาบาล / สิ่งที่ต้องส่งเวรต่อ</th></tr></thead><tbody>${trHtml}</tbody></table>
    </body></html>`);
    w.document.close();
  }

  window.openWardHandoverDialog = function () {
    const dlg = document.getElementById('wardHandoverDialog');
    if (!dlg) return;
    const filterSel = document.getElementById('handoverTagFilter');
    if (filterSel) filterSel.value = '';
    populateHandoverList('');
    if (!dlg.open && typeof dlg.showModal === 'function') dlg.showModal();
  };

  // ==========================================
  // Bind Events on DOMContentLoaded
  // ==========================================
  function initEnhancements() {
    // Navbar triggers
    document.getElementById('btnOpenCommandPalette')?.addEventListener('click', window.openCommandPaletteDialog);
    document.getElementById('btnOpenSnippetFormNav')?.addEventListener('click', () => window.openSnippetFormDialog());
    document.getElementById('btnOpenHandoverNav')?.addEventListener('click', window.openWardHandoverDialog);

    // Edit Modal triggers (Voice Dictation + Snippet Form)
    document.getElementById('btnVoiceDictate')?.addEventListener('click', toggleVoiceDictation);
    document.getElementById('btnOpenSnippetFormFromModal')?.addEventListener('click', () => {
      window.openSnippetFormDialog(null, typeof activeBedNumber === 'number' ? activeBedNumber : 1);
    });

    // Global Ctrl+K / Cmd+K shortcut
    window.addEventListener('keydown', (e) => {
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'k') {
        e.preventDefault();
        if (typeof getCurrentUser === 'function' && !getCurrentUser()) return;
        window.openCommandPaletteDialog();
      }
    });

    // Command Palette input & keyboard nav
    const cmdInput = document.getElementById('cmdPaletteInput');
    if (cmdInput) {
      cmdInput.addEventListener('input', (e) => renderCmdResults(e.target.value));
      cmdInput.addEventListener('keydown', (e) => {
        if (e.key === 'ArrowDown') { e.preventDefault(); updateCmdSelection(cmdSelectedIdx + 1); }
        else if (e.key === 'ArrowUp') { e.preventDefault(); updateCmdSelection(cmdSelectedIdx - 1); }
        else if (e.key === 'Enter') { e.preventDefault(); executeCmdEntry(cmdSelectedIdx); }
      });
    }
    document.getElementById('btnCloseCmdPalette')?.addEventListener('click', () => document.getElementById('commandPaletteDialog')?.close());

    // Dynamic Snippet Form controls
    document.getElementById('btnCloseSnippetForm')?.addEventListener('click', () => document.getElementById('snippetFormDialog')?.close());
    document.getElementById('btnSnippetTabQuick')?.addEventListener('click', () => switchSnippetTab('quick'));
    document.getElementById('btnSnippetTabTemplate')?.addEventListener('click', () => switchSnippetTab('template'));
    document.getElementById('snippetQuickSelect')?.addEventListener('change', (e) => renderQuickFormInputs(e.target.value));
    document.getElementById('snippetTemplateSearch')?.addEventListener('input', (e) => populateTemplateSelect(e.target.value));
    document.getElementById('snippetTemplateSelect')?.addEventListener('change', (e) => {
      const all = typeof window.getFlatTemplates === 'function' ? window.getFlatTemplates() : [];
      const match = all.find(t => t.shortcut === e.target.value);
      if (match) renderTemplateBlankInputs(match);
    });
    document.getElementById('btnSnippetCopy')?.addEventListener('click', () => {
      const txt = document.getElementById('snippetPreviewText')?.value || '';
      if (!txt) return;
      navigator.clipboard?.writeText(txt.replace(/\r?\n/g, '\r\n')).then(() => {
        if (typeof showToast === 'function') showToast('📋 คัดลอกข้อความจากฟอร์มเรียบร้อย', 'success');
      });
    });
    document.getElementById('btnSnippetAppend')?.addEventListener('click', () => {
      const txt = (document.getElementById('snippetPreviewText')?.value || '').trim();
      const bedNum = parseInt(document.getElementById('snippetTargetBedSelect')?.value || '1', 10);
      if (!txt) return;
      document.getElementById('snippetFormDialog')?.close();
      if (typeof window.appendTextToBedWeb === 'function') {
        window.appendTextToBedWeb(bedNum, txt);
      }
    });

    // SBAR Handover controls
    document.getElementById('btnCloseHandover')?.addEventListener('click', () => document.getElementById('wardHandoverDialog')?.close());
    document.getElementById('handoverTagFilter')?.addEventListener('change', (e) => populateHandoverList(e.target.value));
    document.getElementById('btnHandoverSelectAll')?.addEventListener('click', () => {
      document.querySelectorAll('#handoverBedChecklist input[type="checkbox"]').forEach(cb => cb.checked = true);
      rebuildHandoverSummary();
    });
    document.getElementById('btnHandoverClearAll')?.addEventListener('click', () => {
      document.querySelectorAll('#handoverBedChecklist input[type="checkbox"]').forEach(cb => cb.checked = false);
      rebuildHandoverSummary();
    });
    document.getElementById('btnHandoverCopy')?.addEventListener('click', () => {
      const txt = document.getElementById('handoverSummaryText')?.value || '';
      if (!txt) return;
      navigator.clipboard?.writeText(txt.replace(/\r?\n/g, '\r\n')).then(() => {
        if (typeof showToast === 'function') showToast('📋 คัดลอกสรุปส่งเวรทั้งวอร์ดเรียบร้อย', 'success');
      });
    });
    document.getElementById('btnHandoverPrint')?.addEventListener('click', printHandoverA4);
  }

  if (document.readyState === 'loading') {
    document.addEventListener('DOMContentLoaded', initEnhancements);
  } else {
    initEnhancements();
  }
})();
