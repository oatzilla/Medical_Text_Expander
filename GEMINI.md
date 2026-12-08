# Guidelines & Architectural Context for AI Agents - Medical Text Expander

เอกสารนี้สรุปข้อกำหนดทางสถาปัตยกรรม กฎการคอมไพล์ ข้อควรระวังพิเศษ และประวัติการแก้ไขในแต่ละเวอร์ชัน เพื่อให้ AI Agents และนักพัฒนาเข้าใจระบบและทำงานต่อได้อย่างถูกต้อง 100%

---

## 1. ที่ตั้งโปรเจกต์แบบรวมศูนย์เดี่ยว (Unified Single-Directory Architecture)
1. **Primary Workspace & Runtime Directory (Git Repository Root)**: `D:\Medical_Text_Expander`
   - โค้ดต้นฉบับทั้งหมด การคอมไพล์ การจัดการ Git (`main`, `gh-pages`), ข้อมูลเตียงผู้ป่วย (`bed_notes`), คลังเทมเพลต, บัญชีผู้ใช้, และการรันโปรแกรมจริง รวมศูนย์ไว้ที่ไดเรกทอรีนี้เพียงแห่งเดียว 100%
   - ยกเลิกโฟลเดอร์ซ้ำซ้อน (`Desktop\Medical_Text_Expander_Setup`) เพื่อป้องกันปัญหาข้อมูลเตียงแยกสองที่หรือความสับสนเรื่องเวอร์ชัน
2. **Desktop Shortcut**:
   - ผู้ใช้งานเรียกเปิดโปรแกรมผ่าน Shortcut บนหน้าจอเดสก์ท็อป (`C:\Users\GORW01\Desktop\Medical Text Expander.lnk`) ซึ่งชี้เป้าหมายตรงมายัง `D:\Medical_Text_Expander\Medical_Text_Expander.exe` โดยตรงเสมอ

---

## 2. การคอมไพล์และข้อกำหนดทางเทคนิค (.NET 4.8 WinForms)
- **สถาปัตยกรรม**: C# Windows Forms รวมอยู่ในไฟล์เดียว (`MedicalTextExpander.cs`)
- **การพึ่งพา (Dependencies)**: **Zero external NuGet packages** (ใช้เฉพาะไลบรารีมาตรฐานของ .NET 4.8 เช่น `System.Windows.Forms`, `System.Drawing`, `System.Net`, `System.Diagnostics`)
- **คอมไพเลอร์**: `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`
- **คำสั่งคอมไพล์ที่ถูกต้อง**:
  ```cmd
  C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /target:winexe /out:Medical_Text_Expander.exe /platform:anycpu /optimize+ /codepage:65001 /utf8output /win32icon:medical_expander_icon.ico MedicalTextExpander.cs
  ```
- **ข้อควรระวังเรื่อง Encoding**:
  - ห้ามใช้แฟล็ก `/utf8` เพราะคอมไพเลอร์ csc.exe v4.8 ไม่รองรับ (จะเกิดข้อผิดพลาด CS2007) ให้ใช้ `/codepage:65001 /utf8output` เสมอเพื่อให้อ่านและแสดงผลภาษาไทยได้ถูกต้อง ไม่เกิดปัญหาตัวอักษรเพี้ยน

---

## 3. สถาปัตยกรรม Web & Mobile Portal (GitHub Pages)
- ไดเรกทอรีต้นทาง: `web/`
- ไดเรกทอรีสำหรับ GitHub Pages: `docs/` (ต้องซิงค์ไฟล์จาก `web/` มายัง `docs/` เสมอ)
- การ Deploy:
  - สาขา `main`: สำหรับจัดเก็บ Source Code ทั้งหมด
  - สาขา `gh-pages`: Deploy ด้วย Git Plumbing: `git write-tree --prefix=docs/`
- **Cache Busting**: ทุกครั้งที่แก้ `web/app.js` หรือ `web/style.css` ต้องเพิ่มเลขเวอร์ชันใน `index.html` (เช่น `app.js?v=1.5.6`) ทั้งใน `web/` และ `docs/`

---

## 4. กฎการจัดการการขึ้นบรรทัดใหม่ (Newline Normalization: CRLF vs LF)
- **ปัญหาทางเทคนิค**: เบราว์เซอร์บนเว็บ (`<textarea>`) จะจัดเก็บการขึ้นบรรทัดใหม่เป็น Unix LF (`\n`) ขณะที่กล่องข้อความ `TextBox` บน Windows WinForms (Win32 Edit Control) ต้องการ Windows CRLF (`\r\n`) เท่านั้น หากมีเฉพาะ `\n` ข้อความจะเรียงต่อกันเป็นแถวยาวพืด ไม่ยอมตัดบรรทัด
- **วิธีจัดการ**:
  - บน C# Desktop: ใช้ `BedNotesManager.NormalizeNewlines(string s)` แปลงทุกการขึ้นบรรทัดใหม่ให้เป็น `\r\n` เสมอ (ใน `UnescapeJson`, `GetBedNote`, `SaveBedNote`, `ReadFileSafe`, `WriteFileSafe`, `TxtNote_TextChanged`, `TxtNote_KeyDown`)
  - บน Web Portal: ใช้ฟังก์ชัน `normalizeToCRLF(text)` ใน `web/app.js` ก่อนส่งข้อมูลขึ้น Supabase Cloud และก่อนใส่คลิปบอร์ด

---

## 5. กฎความปลอดภัยของ UI และฟอนต์ภาษาไทย
- **SplitterDistance**: หลีกเลี่ยงข้อผิดพลาด `ArgumentOutOfRangeException` ของ SplitContainer โดยใช้ฟังก์ชัน `SetSafeSplitterDistance(int dist)` ที่ตรวจสอบ `Panel1MinSize` และ `Width - Panel2MinSize` เสมอ
- **รักษาแถบไฮไลท์ (`HideSelection = false`)**: ใน `RichTextBox` และ `TextBox` พรีวิว ต้องตั้งค่า `HideSelection = false` เพื่อไม่ให้แถบสีไฮไลท์หลุดหายเมื่อคลิกปุ่มบนแถบเครื่องมือ
- **ฟอนต์ภาษาไทย**: ใช้ `Leelawadee UI` เป็นค่าเริ่มต้น พร้อม Fallback ไปยัง `Segoe UI` เพื่อป้องกันปัญหากล่องสี่เหลี่ยม (Tofu boxes)

---

## 7. กฎการ Release & Push GitHub อัตโนมัติ (Automated Git Commit, Push & Release Rule)
- ทุกครั้งที่มีการพัฒนาฟีเจอร์หรือแก้ไขเวอร์ชันใหม่เสร็จสมบูรณ์ ให้ดำเนินการดังต่อไปนี้โดยอัตโนมัติทันที 100% โดยไม่ต้องรอให้ผู้ใช้สั่งซ้ำ:
  1. คอมไพล์ `Medical_Text_Expander.exe` ผ่าน csc.exe v4.8 และซิงค์ `web/` ไปยัง `docs/` พร้อมปรับเลข Cache Busting (`?v=X.X.X`)
  2. อัปเดต `version.json`, `AssemblyVersion` ใน `MedicalTextExpander.cs`, และตารางประวัติใน `AGENTS.md` / `GEMINI.md`
  3. สเตจและคอมมิต: `git add -A` และ `git commit -m "feat(vX.X.X): ..."`
  4. พุชขึ้น GitHub สาขาหลัก: `git push origin main`
  5. ดีพลอยขึ้น GitHub Pages สาขา `gh-pages` ด้วย Git Plumbing (`git write-tree --prefix=docs/`) และพุช `origin gh-pages`
  6. สร้างและพุช Git Tag: `git tag vX.X.X` และ `git push origin vX.X.X` (GitHub Actions workflow `build.yml` จะสร้าง GitHub Release พร้อมแนบไฟล์อัตโนมัติ)

---

## 6. สรุปประวัติการแก้ไขและเวอร์ชันทั้งหมด (Version History Summary)

| **v2.2.3** | 2026-12-08 | Remove Internal Oracle e-PHIS SQL & Bulk Import Section from Appointment Slip | ลบส่วนนำเข้าเป็นชุดและคำสั่ง SQL / ข้อมูลภายในฐานข้อมูล (Oracle e-PHIS, SELECT lcno, dspname FROM dct, คอมเมนต์ตารางภายใน) ออกจากหน้าต่างทะเบียนรายชื่อแพทย์ในฟอร์มใบนัดชั่วคราว (web/appointment.html, docs/appointment.html, templates/ใบนัดชั่วคราว.html) โดยคงฟังก์ชันค้นหา/เพิ่มรายชื่อแพทย์ทีละคนไว้ตามเดิม |
| **v2.2.2** | 2026-12-08 | Appointment Slip Left Sidebar & Full-Sheet Auto-Fit Layout | ปรับปรุงเลย์เอาต์ฟอร์มใบนัดผู้ป่วยชั่วคราว (web/appointment.html, docs/appointment.html, templates/ใบนัดชั่วคราว.html) ย้ายแถบเครื่องมือจากด้านบนไปเป็นแถบด้านซ้ายแบบ Sticky Sidebar (กว้าง 315px พร้อมปุ่มซ่อน/แสดง) และเพิ่มโหมดพรีวิวพอดีหน้าจออัตโนมัติ (Auto Fit) ให้มองเห็นใบนัด A4 เต็มแผ่นโดยไม่กระทบขนาดพิมพ์จริง A4/A5 |
| **v2.2.1** | 2026-12-08 | Temporary Appointment Slip Integration (TUH Appointment Form) | เพิ่มฟอร์มสร้างใบนัดผู้ป่วยชั่วคราว รพ.ธรรมศาสตร์ฯ (web/appointment.html, docs/appointment.html, templates/ใบนัดชั่วคราว.html) พร้อมบาร์โค้ด HN Code 39 อัตโนมัติ, ค้นหาหน่วยตรวจ/คลินิกย่อย, ค้นหารายชื่อแพทย์ด้วยเลข ว., ลายน้ำกำหนดเอง และพิมพ์ A4/A5; เชื่อมปุ่มเปิดใช้งานตรงทั้งบน Desktop WinForms (แถบเครื่องมือบน, แถบคีย์ด่วน, เมนู Tray และคลังเอกสาร WardDocumentCenterDialog รองรับ .html/.htm) และบนแถบ Navbar ของ Web & Mobile Portal ครบ 100% |
| **v2.2.0** | 2026-12-08 | Cross-Machine Bed-Sync Upsert Fix, Rehab/Dialysis/Ward Diagnoses (142 Templates, 34 NIC/NOC) & Security/Stability Hardening | แก้ไขการซิงค์จำนวนเตียงข้ามเครื่องและป้องกันข้อมูลเตียงใหม่สูญหายด้วย PostgREST Upsert (bed_notes และ Row 100/101/102) พร้อมตรวจจับ updated_at ของ Row 101 บน Cloud Polling, รักษา TotalBeds & bedsData, ปลดล็อกข้อจำกัด 30 เตียงใน ComboBoxes/Swap/NIC-NOC; ขยายคลังเทมเพลตจาก 121 เป็น 142 เทมเพลต (24 หมวดหมู่: Cat 22 Rehabilitation Medicine, Cat 23 Dialysis & Complications, Cat 24 Essential Ward Care) และแผนการพยาบาล NANDA-I/NIC/NOC จาก 22 เป็น 34 ข้อวินิจฉัยพร้อมตัวกรองหมวดหมู่แบบไดนามิกครบทั้ง Desktop & Web; เสริมความปลอดภัยและเสถียรภาพ (FlushSave ก่อนสลับ Workspace, Path Traversal Guard, Drip Calculator Clamp, Hook Auth Gate & Async Post, Web XSS/OTP/non-HTTPS SHA-256 Fallback, JSON Round-Trip & GDI+ Leak Fixes) |
| **v2.1.0** | 2026-10-30 | Stroke Rehabilitation & Post-Contrast Media / Radiation Nursing Care | เพิ่มข้อวินิจฉัยและแผนการพยาบาล Stroke Rehabilitation (NANDA-I 00311 / .strokerehab) ฟื้นฟูสมรรถภาพผู้ป่วยโรคหลอดเลือดสมอง จัดท่า Functional position ป้องกันข้อไหล่หลุดหลวม (Shoulder subluxation) ปลายเท้าตก กายภาพบำบัด Bobath และฝึกการกลืนปลอดภัย, เพิ่มข้อวินิจฉัยและแผนการพยาบาลการดูแลหลังได้รับสารทึบแสงและรังสี (NANDA-I 00205 / .contrastcare / .postradcare) เฝ้าระวังอาการแพ้สารทึบแสง ป้องกันภาวะไตเสื่อมเฉียบพลัน (CIN) ติดตาม Strict I/O และการดูแลผิวหนัง/บรรเทาผลข้างเคียงหลังได้รับรังสี, ขยายคลังข้อวินิจฉัยและกิจกรรมการพยาบาลรวมเป็น 121 เทมเพลต (Category 21 ใหม่) และแผนการพยาบาลสากล NANDA-I/NIC/NOC รวมเป็น 22 ข้อวินิจฉัย พร้อมซิงค์ Supabase Cloud (Row 102) ทันที |
| **v2.0.1** | 2026-10-30 | Fix BedNotesForm.SelectBed Startup NullReferenceException | แก้ไขข้อผิดพลาด NullReferenceException ใน BedNotesForm.SelectBed ขณะเปิดโปรแกรม (Startup UI Lifecycle Guard): ป้องกันการเรียก SelectBed ก่อนที่กล่องข้อความบันทึกข้อมูลเตียง (txtNote) และส่วนหัวเตียง (lblBedTitle) จะถูกสร้างเสร็จสมบูรณ์ พร้อมเพิ่ม Null Safety Guards ใน SelectBed และ UpdateCharCount 100% |
| **v2.0.0** | 2026-10-30 | Dynamic Ward Bed Architecture (1-60 Beds), Zero-Config Defaults & INI Password Hash Protection | ปรับปรุงสถาปัตยกรรมเตียงหอผู้ป่วยแบบยืดหยุ่น (Dynamic Ward Bed Architecture 1-60 เตียง, ค่าเริ่มต้น 30 เตียง): รองรับการขยาย/ลดจำนวนเตียงตามขนาดวอร์ดจริง พร้อมปรับขนาดปุ่มแสดงผลอัตโนมัติ (Dynamic Responsive Grid), ระบบกำหนดค่าเริ่มต้นอัตโนมัติพร้อมใช้งานทันที (Zero-Configuration Out-of-the-Box Defaults): ค่า Supabase URL, Key, GitHub Repo, FontSize 9.5, Admin PIN 9844 พร้อมสร้างไฟล์ expander_settings.ini อัตโนมัติเมื่อนำโปรแกรมไปใช้งานที่เครื่องอื่นโดยไม่ต้องตั้งค่าเอง, ระบบรักษาความปลอดภัยและความลับของไฟล์ตั้งค่า: เข้ารหัสรหัสผ่านแอดมินด้วย SHA-256 (AdminPasswordHash) ปราศจาก Plaintext ในไฟล์ INI พร้อมซ่อน Mask Public API Key ใน UI และป้องกันการรั่วไหลด้วย .gitignore, ซิงค์โครงสร้างจำนวนเตียงข้ามระบบ (Cross-Platform Ward Beds Cloud Sync): ซิงค์ ward_config ผ่าน Supabase Cloud (Row 101) และเชื่อมโยงทั้ง Desktop WinForms และ Web & Mobile Portal 100% |
| **v1.9.9** | 2026-10-09 | Free HTTP REST Email API (Resend / Brevo) OTP Password Recovery & Ward Master PIN Fallback | ระบบกู้คืนรหัสผ่านด้วยรหัสยืนยัน OTP 6 หลักผ่านฟรี HTTP REST Email API (Resend ฟรี 3,000 ฉบับ/เดือน, Brevo ฟรี 300 ฉบับ/วัน ~9,000/เดือน): ตรวจจับผู้ให้บริการและ URL Endpoint อัตโนมัติจากรูปแบบ API Key (re_... สำหรับ Resend, xkeysib-... สำหรับ Brevo), ระบบสกัดและจัดรูปแบบอีเมลผู้ส่ง (Sender Regex Sanitization) ป้องกันข้อผิดพลาด invalid sender email บน Brevo 100%, ซ่อนการแสดงตัวเลข PIN 9844 ออกจาก UI และข้อความเตือนทั้งหมดเพื่อความปลอดภัยของวอร์ด, ระบบปลดล็อกฉุกเฉินวอร์ด (Master Ward PIN Fallback) ป้องกันพยาบาลติดขัดกรณีไม่ได้ลงทะเบียนอีเมลหรือเน็ตภายนอกขัดข้อง, ลบอักขระตัวคั่น Backslash (\) ทั้งหมดออกจากคลังเทมเพลตและระบบแยกเวร (Clean Template Backslash Sanitization) ทั้งใน Supabase Cloud Row 102, Desktop WinForms และ Web Portal 100%, หน้าต่าง Admin ตั้งค่า Email API และทดสอบส่งอีเมลทันที พร้อมซิงค์ email_config ข้าม Desktop WinForms และ Web Portal ผ่าน Supabase Cloud Row 101 สมบูรณ์ 100% |
| **v1.9.8** | 2026-10-07 | Auto-Sequence & Version Control for Ward Documents Center | ระบบกำหนดเลขลำดับอัตโนมัติ (Auto-Sequence Number #1, #2...) และเลขเวอร์ชันอัตโนมัติ (Auto-Version v1.0, v1.1...) ในคลังเอกสาร & แบบฟอร์มวอร์ด: ตรวจจับชื่อไฟล์เพื่อต่อยอดเวอร์ชันอัตโนมัติเมื่ออัปโหลดซ้ำ/แทนที่ไฟล์เดิม, แสดงป้ายลำดับและเวอร์ชันชัดเจนบน Desktop (คอลัมน์ลำดับ & เวอร์ชัน ใน ListView) และ Web Portal (Badge บนการ์ดเอกสาร), รองรับการปรับแก้ลำดับและเวอร์ชันได้อิสระในคิวอัปโหลดและหน้าต่างแก้ไขเอกสาร (Edit Dialog/Modal) พร้อมซิงค์ Supabase Cloud (Row 100) และ catalog.json ทันที |
| **v1.9.7** | 2026-10-07 | Supabase Database Egress Optimization & Zero Data Loss Cloud Sync | ปรับปรุงประสิทธิภาพเครือข่ายและลด Database Egress บน Supabase Cloud มากกว่า 95%: ตรวจสอบ Metadata (bed_number, updated_at) ล่วงหน้าลดขนาดข้อมูลจาก 50-200 KB เหลือ ~1.5 KB เมื่อไม่มีการแก้ไขเตียง พร้อมระบบ Full Reconciliation ทุก 5 นาที, ปรับรอบเวลา Polling จาก 3 วินาทีเป็น 15 วินาที พร้อม Request Overlap Guard ป้องกันคำขอซ้ำซ้อน และ Exponential Backoff เมื่อเน็ตหลุด (สูงสุด 120 วินาที), หยุด Polling บนเว็บทันทีขณะย่อแท็บ/สลับหน้าต่าง (visibilitychange) และหลัง Logout, โหลดคลังเอกสาร Base64 (Row 100) แบบ On-Demand เมื่อเปิดเมนูเอกสารพร้อมระบบแคช timestamp, และปรับปรุงให้ Writers ทุกตัวส่ง updated_at เสมอ |
| **v1.9.6** | 2026-10-05 | International Standard NANDA-I, NIC, NOC Nursing Care Plan Builder | ระบบแผนการพยาบาลมาตรฐานสากล NANDA-I, NIC, NOC ครอบคลุม 20 ข้อวินิจฉัยทางการพยาบาลที่พบบ่อยในหอผู้ป่วย พร้อมเชื่อมโยง NANDA-I (ปัญหา/รหัสมาตรฐาน), NOC (เกณฑ์ผลลัพธ์และเป้าหมายทางการพยาบาล), และ NIC (กิจกรรมการพยาบาลแยกตามเวร เช้า/บ่าย/ดึก/ทุกเวร) แบบ Interactive Checkboxes, ระบบสร้างบันทึก Focus Charting (DAR) อัตโนมัติแบบ Real-Time พร้อมปุ่มแทรกลงเตียง 1-30 ในคลิกเดียวและปุ่มคัดลอกลงคลิปบอร์ดสำหรับ e-PHIS / HIS โรงพยาบาล, รองรับเต็มรูปแบบทั้ง Desktop WinForms (ปุ่มลัด Alt+N, ปุ่ม [🩺 NIC / NOC] แถบหัวเรื่อง, ปุ่ม [🩺 แผนการพยาบาล NIC/NOC] เหนือบันทึกเตียง) และ Web & Mobile Cloud Portal (ปุ่มบน Navbar และในหน้าต่างแก้ไขเตียง) |
| **v1.9.5** | 2026-10-05 | Dynamic Auto-Updater, Cloud Templates (Row 102), Cancel SMB LAN & Admin Settings Confidentiality | แก้ปัญหาการแจ้งเตือนอัปเดตวนลูปและป้องกันการดาวน์เกรดทับเวอร์ชันใหม่ (Dynamic Auto-Updater & Anti-Downgrade Protection), ดึงเลขเวอร์ชันจาก version.json และ AssemblyFileVersion 1.9.5.0 อัตโนมัติ, แสดงป้ายเวอร์ชันชัดเจนทุกหน้าต่าง, ยกเลิกการแชร์ SMB LAN (\\192.168.134.1\Users\Public\share) อย่างสมบูรณ์ 100%, ย้ายระบบจัดเก็บและซิงค์คลัง 118 เทมเพลตขึ้น Supabase Cloud (Row 102) ทำงานร่วมกับ GitHub Raw แบบเรียลไทม์, รวมระบบพักหน้าจออัตโนมัติ (Idle Session Timeout 15 นาที) และ Smart Activity Tracking ทั้งบน Desktop และ Web Portal, ระบบรักษาความลับขั้นสูงสุดของหน้าตั้งค่าระบบ (Admin Settings Confidentiality): ซ่อนปุ่มตั้งค่าระบบ Cloud จากพยาบาล/ผู้ใช้ทั่วไป 100%, บังคับยืนยันรหัสผ่าน Admin ซ้ำก่อนเปิดหน้าต่างเสมอ, ปิดบัง (Mask) Anon Public API Key, และยกเลิกการกรอกชื่อผู้ใช้ 'admin' ค้างไว้ล่วงหน้าในหน้าต่างเข้าสู่ระบบ (Clean Blank Username Field) ทั้งบน Desktop และ Web Portal |
| **v1.9.4** | 2026-10-05 | Admin Username & Direct Template Edit & Idle Session Timeout | อนุญาตให้แก้ไขชื่อผู้ใช้งาน (Username) ของ Admin และผู้ใช้ทั่วไปได้โดยตรงทั้งบน Desktop และ Web Portal โดยคงสิทธิ์การจัดการและเตียง Slot 0 สมบูรณ์ 100%, ปลดล็อกให้สามารถคลิกพิมพ์แก้ไขข้อความในกล่องเทมเพลต (Raw Text) ได้โดยตรงทันที ไม่ติด ReadOnly ทั้งบน Desktop Palette (F8) และ Web Modal, เพิ่มปุ่ม [💾 บันทึกทับเทมเพลต] บน PaletteForm บันทึกทับลง medical_templates.txt ได้ทันที, และระบบพักหน้าจออัตโนมัติ (Idle Session Timeout) |
| **v1.9.3** | 2026-10-05 | Bone Cancer & Radiotherapy DAR & Universal App Icon | เพิ่มหมวด 20: การพยาบาลผู้ป่วยมะเร็งกระดูกและรังสีรักษา รวม 8 ข้อวินิจฉัยและกิจกรรมการพยาบาล Focus Charting (DAR) แยก 3 เวรชัดเจน (ยอดรวมคลังขยายเป็น 118 เทมเพลต), ป้องกันปุ่มแถบด้านบนซ้อนทับกันเมื่อย่อหน้าต่าง, และแก้ไขไอคอนโปรแกรมให้คมชัดทุกหน้าต่างด้วย Program.GetAppIcon() |
| **v1.9.2** | 2026-10-04 | Top Header Bar Overlap Fix | แก้ไขปัญหาแถบหัวเรื่องด้านบนซ้อนทับกัน (Top Header Bar Overlap Fix): ออกแบบระบบคำนวณพิกัด RepositionTopControls ใหม่ทั้งหมด จัดลำดับชื่อหัวเรื่อง ป้ายสถานะ Cloud ปุ่มบัญชีผู้ใช้ และแถบเครื่องมือด้านขวา ป้องกันปุ่มคำนวณ SOS/ยา และคลังข้อวินิจฉัยซ้อนทับหัวเรื่อง ปรับซ่อนปุ่มลัดซ้ำซ้อนเมื่อหน้าจอปกติ (< 1260px) โดยยังคงมีให้ใช้บนแผงคีย์ด่วนเหนือบันทึกเตียง 100% |
| **v1.9.1** | 2026-10-04 | Dialog Layout Overlap Fix | แก้ไขปัญหาหน้าต่างลงทะเบียนและเข้าสู่ระบบทับซ้อน (Dialog Layout Fix): ปรับสถาปัตยกรรมคอนเทนเนอร์เป็น pnlContent แยกส่วนชัดเจน ป้องกันแถบ Header ทับช่องกรอกข้อมูล Username/Password แสดงผลคมชัด สวยงาม 100% พร้อมจัดลำดับ Docking ของ User Management Dialog |
| **v1.9.0** | 2026-10-04 | Mandatory Login & Self-Registration | ระบบหน้าต่างเข้าสู่ระบบบังคับก่อนใช้งาน (Mandatory Authentication Gate) ทั้งบน Desktop และ Web Portal, ระบบลงทะเบียนผู้ใช้ใหม่ด้วยตนเอง (Self-Registration) และเข้าใช้งานเตียงของตนเองได้ทันที, การแยกข้อมูลเตียง 1-30 และ Local Drafts ของแต่ละคนอย่างสมบูรณ์โดยข้อมูลเดิมคงอยู่ครบถ้วนในบัญชี Admin, ระบบ Admin ควบคุม (สลับดูเตียง/รีเซ็ตรหัส/ระงับบัญชี/ลบบัญชีและล้างเตียง Cloud), และระบบ Remember Me พร้อมความปลอดภัย SHA-256 เต็มรูปแบบ |
| **v1.8.0** | 2026-10-03 | Multi-User Isolated Workspaces & Admin Control | ระบบรองรับหลายผู้ใช้ (Multi-User) โดยแต่ละคนมีชุดเตียง 1-30 แยกอิสระเป็นของตนเอง โดยข้อมูลเตียง 1-30 เดิมคงอยู่ 100% เป็นของ Admin (Slot 0) พร้อมระบบล็อกอิน SHA-256, จัดการผู้ใช้ (เพิ่ม/แก้ไข/ลบ/สลับดูเตียง), แถบแจ้งเตือนสีอำพัน (Amber Banner) เมื่อ Admin เข้าไปตรวจดู/จัดการเตียงของพยาบาล และระบบซิงค์ Row 101 บน Supabase สมบูรณ์ทั้ง Desktop WinForms และ Web Portal |
| **v1.7.0** | 2026-10-03 | Clean Bed Titles & Remove Color Text | นำคำอธิบายชื่อสีตามเลขเตียง (เช่น ฟ้าคราม, เขียวมรกต) ออกจากหัวเรื่องหน้าต่างบันทึกเตียง (Header Title) และ Tooltip บน Desktop Program ให้แสดงเฉพาะหมายเลขเตียง เช่น '🛏️ ข้อมูลผู้ป่วย เตียง 01' สะอาดตา กระชับ เป็นมืออาชีพ โดยยังคงโทนสีประจำเตียงตามเดิม |
| **v1.6.9** | 2026-10-03 | Admin Document Management Center | ปรับปรุงระบบจัดการเอกสารสำหรับ Admin ครบวงจร ทั้งบน Desktop Program และ Web Portal: เพิ่มปุ่ม [✏️ แก้ไขชื่อ & หมวดหมู่] (Edit Name/Category), ปุ่ม [🗑️ ลบเอกสารออกจากระบบ] (Delete Document) พร้อมระบบยืนยันความปลอดภัยและซิงค์ Cloud, ปุ่ม [🔄 เปลี่ยน/แทนที่ไฟล์เดิม] (Replace File), ตาราง ListView แสดงรายละเอียดเอกสารชัดเจน พร้อมช่องค้นหา Real-Time และตัวกรองหมวดหมู่ |
| **v1.6.8** | 2026-10-03 | Flex-Shrink Scroll Fix & Auto-Scroll | แก้ไขปัญหา Flexbox flex-shrink ที่ล็อกความสูงหน้าต่างอัปโหลดเอกสารบนเว็บ ทำให้หน้าต่างเลื่อนลง (Scroll) ไม่ได้บนหน้าจอขนาดกะทัดรัด (เช่น แล็ปท็อป/แท็บเล็ต) ให้แสดง Scrollbar สีเขียวเด่นชัด เลื่อนได้เต็มความสูงจนเห็นปุ่ม [บันทึกและอัปโหลดเอกสารขึ้น Cloud] สมบูรณ์ 100% พร้อมระบบ Auto-Scroll ลงมายังฟอร์มเมื่อปลดล็อกหรือเพิ่มไฟล์ |
| **v1.6.7** | 2026-10-03 | Modal Scroll Fix & Multi-File Upload Queue | แก้ไขปัญหาหน้าต่างอัปโหลดเอกสารเลื่อนหน้าจอ (Scroll) ไม่ได้ ให้สามารถเลื่อนลงมากดปุ่มบันทึกได้ทุกขนาดหน้าจอ, เพิ่มระบบอัปโหลดหลายไฟล์พร้อมกัน (Multi-File Upload Queue) พร้อมแถบพรีวิวคิวไฟล์ ปรับแต่งชื่อเอกสารและหมวดหมู่แยกตามไฟล์ก่อนส่งขึ้น Cloud ทั้งบน Web Portal และ Desktop Application |
| **v1.6.6** | 2026-10-03 | Ward Documents & Forms Center | ปรับเปลี่ยนปุ่มบน Navbar ทั้งบน Web Portal และ Desktop เป็น [ 📁 เอกสาร & แบบฟอร์มวอร์ด ] ยกระดับเป็นศูนย์รวมเอกสารประจำวอร์ด รองรับการดาวน์โหลดและจัดเก็บเอกสารหลากหลายประเภท (Excel I/O, Word, PDF, แบบประเมิน, CPG) พร้อมระบบค้นหา แยกหมวดหมู่ และหน้าต่าง Admin จัดการ/อัปโหลดเอกสารใหม่ |
| **v1.6.5** | 2026-10-03 | Ward Forms & Excel I/O Template Center | เพิ่มระบบคลังแบบฟอร์มประจำวอร์ด รองรับการดาวน์โหลดไฟล์ Excel (.xlsx) บันทึก I/O ทั้งบน Desktop และ Web Portal พร้อมหน้าต่าง Admin Template Manager อัปโหลดไฟล์เวอร์ชันใหม่ขึ้น Cloud ได้ตลอดเวลาโดยไม่ต้องแก้โค้ด |
| **v1.6.4** | 2026-10-02 | Quick Snippet Dialog & Shift Nursing Actions | ปรับปรุงปุ่มคีย์ด่วน 12 ปุ่มให้เปิดหน้าต่าง QuickSnippetSelectorDialog เลือกไฮไลท์คัดลอกหรือแทรกลงเตียงเฉพาะส่วนได้, แยกกิจกรรมการพยาบาล [ACTION] ตามเวรเช้า (08-16), เวรบ่าย (16-24), เวรดึก (24-08) ใน 12 หัวข้อหลัก พร้อมตรวจจับเวรปัจจุบันอัตโนมัติ และระบบกรองเวรบน Desktop Palette (F8) และ Web & Mobile Cloud Portal |
| **v1.6.3** | 2026-10-01 | Goal Identification & Ortho Quick Keys | ระบุเป้าหมายทางการพยาบาล [GOAL] ในข้อวินิจฉัย/DAR ครบทั้ง 110 เทมเพลต และปรับปรุงปุ่มคีย์ด่วนสีขาวเป็นข้อวินิจฉัย Orthopedic ที่พบบ่อย 12 ปุ่ม (Pre-op, Post-op, Pain, Wound, Drain, CMS Check, Rehab, TKA, THA, Spine, Cast, Fall) แทรก DAR ลงเตียงได้ทันที |
| **v1.6.2** | 2026-10-01 | Action Line-by-Line Bullets | จัดรูปแบบกิจกรรมการพยาบาล [ACTION] ในเทมเพลตทั้งหมด 110 หัวข้อ แยกรายการทีละบรรทัดด้วยข้อ (- ) ไม่เรียงต่อกันเป็นเรียงความ ใช้งานง่ายบน Desktop, Web และ e-PHIS |
| **v1.6.1** | 2026-10-01 | Palliative, Neuro & Ventilator DAR | เพิ่ม 24 เทมเพลตใหม่: การพยาบาลระยะสุดท้าย, ระบบประสาท, ใส่เครื่องช่วยหายใจ และการกู้ชีพ/วิกฤต (ยอดรวมคลังขยายเป็น 110 หัวข้อ) พร้อมตัวกรองใหม่ |
| **v1.6.0** | 2026-10-01 | Admin Security & Remove Paste | นำปุ่มวางลง e-PHIS ออกจาก BedNotesForm ตามสั่ง, เพิ่มระบบล็อกรหัสผ่านผู้ดูแลระบบ (Admin Password: 9844) ก่อนเข้าหน้าต่างตั้งค่าเครือข่าย/ซิงค์วอร์ด และแก้ไขเทมเพลต |
| **v1.5.9** | 2026-10-01 | Safe Bed Modal & Start at Top | แก้ปัญหาป็อปอัพข้อมูลผู้ป่วยปิดตัวเองลงทำให้ข้อมูลหาย โดยเพิ่ม Safe Backdrop Click, ยืนยันก่อนปิด (Confirm Discard), ระบบสำรอง Real-Time Auto-Draft ใน LocalStorage 100%, และปรับให้เคอร์เซอร์และมุมมองเริ่มที่บรรทัดบนสุด |
| **v1.5.8** | 2026-10-01 | Drag & Drop Swapping & Compact View | ระบบลากสลับ/ย้ายเตียงผู้ป่วยด้วยเมาส์และทัชสกรีน (Touch Drag บน iPad/มือถือ) พร้อมปุ่มสลับมุมมองตารางเตียงแบบกะทัดรัด (Compact View) ไม่ต้องเลื่อนจอเยอะ |
| **v1.5.7** | 2026-10-01 | Patient Bed Swap & Transfer | เพิ่มฟังก์ชันสลับ/ย้ายเตียงผู้ป่วยทั้ง Desktop (ปุ่มสลับเตียง, BedSwapDialog, เมนูคลิกขวาเตียง 1-30) และ Web Portal (swapModal, ปุ่มย้าย/สลับบนการ์ด) พร้อมสำรองประวัติและสลับตัวเตือนหัตถการอัตโนมัติ |
| **v1.5.6** | 2026-09-30 | Universal Newline Normalization | แก้ปัญหาข้อความจากเว็บเรียงต่อกันไม่ยอมตัดบรรทัดบน Desktop โดยเพิ่ม `NormalizeNewlines` (`\r\n`) ใน C# และ `normalizeToCRLF` บน Web Portal พร้อมระบบ Auto-Heal ใน TextChanged |
| **v1.5.5** | 2026-09-30 | Smart Partial Selection Copy | แก้ปัญหาคัดลอกข้อความเฉพาะส่วนที่เลือก (`SelectedText`) แต่ได้ทั้งเทมเพลต เพิ่ม Right-Click Context Menu, Ctrl+A, และปุ่มแสดงสถานะคัดลอก |
| **v1.5.4** | 2026-09-30 | Electrolytes & Critical Labs DAR | เพิ่ม 24 เทมเพลตใหม่: เกลือแร่ (Hypo/Hyper K, Na, Ca, Mg, PO4 รวม 10 หัวข้อ) และผลแล็บวิกฤต (Anemia, Sepsis, Acidosis, AKI, Hepatitis ฯลฯ รวม 14 หัวข้อ) ยอดรวมคลังขยายเป็น 86 หัวข้อ |
| **v1.5.3** | 2026-09-30 | Category Filter & Modal Polish | แก้ไขตัวกรองหมวดหมู่ใน PaletteForm ให้จับคู่ด้วยรหัสตัวเลข ป้องกัน Encoding หลุด, ปรับแต่ง Web Modal กะทัดรัด ป้องกัน Scrollbar ทะลุ |
| **v1.5.2** | 2026-09-30 | UI Header 2 ชั้น & Tofu Fix | แก้ปัญหาปุ่มล้นทับชื่อโรคด้วยระบบ Header 2 ชั้น, แก้ปัญหากล่องสี่เหลี่ยมภาษาไทยด้วยฟอนต์ Leelawadee UI, ขยาย Web Modal เป็น 1240px |
| **v1.5.1** | 2026-09-29 | Desktop PaletteForm (F8) | เปิดตัวคลังเทมเพลตแบบโต้ตอบบน Desktop (กด F8) จัดรูปแบบสี Focus Charting (DAR) สวยงาม พร้อมปุ่มแทรกเตียงและวางลง e-PHIS ทันที |
| **v1.5.0** | 2026-09-29 | Orthopedic DAR Templates | เพิ่มเทมเพลตศัลยกรรมกระดูกและข้อ (TKA, UKA, THA, BHA, Spine, ORIF, Cast) รวม 62 หัวข้อ และเปิดตัว Web DAR Catalog |
| **v1.4.1** | 2026-09-28 | Self-Healing Single-Instance | ระบบ Two-Way Named Events Handshake ตรวจจับและกำจัดโปรเซสที่ค้าง (Hung processes) ใน Task Manager อัตโนมัติ |
| **v1.4.0** | 2026-09-28 | Web & Mobile Portal | เปิดตัวระบบเว็บแอปพลิเคชัน Responsive สำหรับสมาร์ทโฟน/แท็บเล็ตในวอร์ด พร้อมระบบสแกน QR Code สำหรับกลุ่ม LINE |
| **v1.3.0 - v1.3.2** | 2026-09-27 | Supabase Cloud Real-Time Sync | ซิงค์เตียง 1-30 และประวัติย้อนหลังผ่าน Supabase PostgreSQL API แบบ Offline-First (< 1ms) ปลอดภัย ลื่นไหล ไม่ค้าง |
| **v1.0.0 - v1.2.2** | 2026-09-25 | Core Architecture & Auto-Updater | ระบบ Low-level Keyboard Hook Text Expander, จัดการเตียง 1-30, ระบบอัปเดตอัตโนมัติผ่าน GitHub Releases |

> **หมายเหตุ**: สำหรับบันทึกประวัติการพัฒนาและรายละเอียดการเปลี่ยนแปลงแบบเจาะลึกในแต่ละไฟล์ สามารถอ่านเพิ่มเติมได้ที่ไฟล์ `CHANGELOG.md`
