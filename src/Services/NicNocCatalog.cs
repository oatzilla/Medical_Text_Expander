using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace MedicalTextExpander {
    // ==========================================================================
    // International Standard NANDA-I, NIC, NOC Models, Catalog & Form (v1.9.6)
    // ==========================================================================
    public class NicNocActivityItem {
        public string Text { get; set; }
        public string Shift { get; set; } // "all", "morning", "afternoon", "night"
        public bool IsChecked { get; set; }

        public NicNocActivityItem(string text, string shift = "all", bool isChecked = true) {
            Text = text;
            Shift = shift;
            IsChecked = isChecked;
        }
    }

    public class NicNocDiagnosisItem {
        public string Code { get; set; }
        public string Name { get; set; }
        public string Domain { get; set; }
        public string Category { get; set; }
        public string RelatedTo { get; set; }
        public string DefaultSubjective { get; set; }
        public string DefaultObjective { get; set; }
        public string DefaultGoal { get; set; }
        public List<NicNocActivityItem> Interventions { get; set; }
        public string DefaultResponse { get; set; }

        public NicNocDiagnosisItem(string code, string name, string domain, string category, string relatedTo,
                                   string subj, string obj, string goal, List<NicNocActivityItem> acts, string resp) {
            Code = code;
            Name = name;
            Domain = domain;
            Category = category;
            RelatedTo = relatedTo;
            DefaultSubjective = subj;
            DefaultObjective = obj;
            DefaultGoal = goal;
            Interventions = acts ?? new List<NicNocActivityItem>();
            DefaultResponse = resp;
        }
    }

    public static class NicNocCatalog {
        private static List<NicNocDiagnosisItem> items;
        public static List<NicNocDiagnosisItem> GetAll() {
            if (items == null) {
                items = InitializeCatalog();
            }
            return items;
        }

        private static List<NicNocDiagnosisItem> InitializeCatalog() {
            var list = new List<NicNocDiagnosisItem>();
            list.Add(new NicNocDiagnosisItem(
                @"00132",
                @"ปวดเฉียบพลัน (Acute Pain)",
                @"12. Comfort (ความสุขสบาย)",
                @"ความปวดและการบรรเทา",
                @"การบาดเจ็บของเนื้อเยื่อจากการผ่าตัด / กระดูกหัก / การอักเสบเฉียบพลัน",
                @"ผู้ป่วยบ่นปวดแผลผ่าตัด Pain score 7/10 ลักษณะปวดตึงแน่นและแปล๊บๆ บริเวณรอยโรค",
                @"สีหน้าหน้านิ่วคิ้วขมวด มีอาการกระสับกระส่าย V/S: BP 138/85 mmHg, PR 92 bpm",
                @"ระดับความปวดลดลง (Pain Level: NOC 2102) - Pain score ≤ 3/10 ภายใน 30-60 นาที, สีหน้าผ่อนคลาย, สามารถนอนหลับพักผ่อนได้",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"ประเมินระดับความปวด ตำแหน่ง ลักษณะ และ Pain score (0-10) ทุก 4 ชั่วโมง และประเมินซ้ำหลังให้ยาบรรเทาปวด 30-60 นาที", @"all", true),
                    new NicNocActivityItem(@"จัดท่านอนที่ช่วยลดแรงดึงรั้งของแผลผ่าตัด (Semi-Fowler's position) และหนุนหมอนรองรับส่วนที่บาดเจ็บให้อยู่ในแนวปกติ", @"all", true),
                    new NicNocActivityItem(@"ดูแลให้ได้รับยาบรรเทาปวดตามแผนการรักษาของแพทย์อย่างตรงเวลา และติดตามอาการข้างเคียง (คลื่นไส้, เวียนศีรษะ, ง่วงซึม)", @"all", true),
                    new NicNocActivityItem(@"สอนและแนะนำเทคนิคการผ่อนคลาย (Deep breathing exercise) และการเบี่ยงเบนความสนใจ (Distraction) ขณะมีอาการปวด", @"morning", true),
                    new NicNocActivityItem(@"ประคบเย็น/อุ่นบริเวณรอบรอยโรคตามข้อบ่งชี้ทางการแพทย์เพื่อลดอาการบวมและลดการส่งสัญญาณความปวด", @"afternoon", false),
                    new NicNocActivityItem(@"จัดสิ่งแวดล้อมให้เงียบสงบ ลดแสงไฟและเสียงรบกวนในเวลากลางคืนเพื่อส่งเสริมการนอนหลับพักผ่อน", @"night", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): Pain score ลดลงเหลือ 2/10 หลังได้รับยา 30 นาที นอนหลับพักผ่อนได้ สีหน้าผ่อนคลาย ไม่มีอาการคลื่นไส้อาเจียน"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00085",
                @"การเคลื่อนไหวร่างกายบกพร่อง (Impaired Physical Mobility)",
                @"4. Activity/Rest (กิจกรรมและการพักผ่อน)",
                @"การเคลื่อนไหวและกระดูก",
                @"ภาวะหลังผ่าตัดกระดูกและข้อ / ใส่เฝือก / ความปวด / กล้ามเนื้ออ่อนแรง",
                @"ผู้ป่วยบอกขยับตัวลำบาก กลัวแผลแยก กลัวเจ็บเวลาขยับขาข้างที่ผ่าตัด",
                @"นอนอยู่บนเตียง ต้องพึ่งพาผู้ดูแลในการทำกิจวัตรประจำวัน มีข้อจำกัดในการงอและเหยียดข้อ ใส่เฝือก/Slab",
                @"การเคลื่อนไหว (Mobility: NOC 0208) - สามารถพลิกตะแคงตัวและบริหารกล้ามเนื้อได้ถูกต้อง, ลุกนั่งข้างเตียงและทรงตัวได้ปลอดภัย, ไม่เกิดข้อติดแข็ง",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"สอนและกระตุ้นการออกกำลังกล้ามเนื้อแบบเกร็งค้าง (Isometric exercise / Ankle pumping) 10-15 ครั้ง/รอบ วันละ 3-4 รอบ", @"morning", true),
                    new NicNocActivityItem(@"ช่วยเหลือและกระตุ้นการพลิกตะแคงตัวเปลี่ยนท่าอย่างน้อยทุก 2 ชั่วโมง เพื่อป้องกันภาวะแทรกซ้อนจากการนอนนิ่ง", @"all", true),
                    new NicNocActivityItem(@"ช่วยเหลือในการฝึกทำกิจวัตรประจำวันเท่าที่ทำได้ (Self-care assistance) เพื่อส่งเสริมความมั่นใจและการฟื้นตัว", @"all", true),
                    new NicNocActivityItem(@"ประสานงานร่วมกับนักกายภาพบำบัดในการฝึกใช้อุปกรณ์ช่วยเดิน (Walker / Crutches) ตามระดับ Weight bearing ที่แพทย์อนุญาต", @"morning", true),
                    new NicNocActivityItem(@"จัดท่าและแนวลำตัว (Body alignment) ให้อยู่ในท่าที่ถูกต้องเพื่อป้องกันการหดรั้งของข้อและกล้ามเนื้อ", @"night", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): ผู้ป่วยสามารถทำ Ankle pumping exercises ได้ถูกต้อง ลุกนั่งข้างเตียงได้โดยไม่มีอาการหน้ามืดเวียนศีรษะ"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00155",
                @"เสี่ยงต่อการพลัดตกหกล้ม (Risk for Falls)",
                @"11. Safety/Protection (ความปลอดภัย)",
                @"ความปลอดภัยของผู้ป่วย",
                @"ภาวะหลังผ่าตัด, ได้รับยาแก้ปวด/ยานอนหลับ, อายุมาก, แขนขาอ่อนแรง",
                @"ผู้ป่วยบอกขาล้า ทรงตัวยังไม่มั่นคง มีอาการมึนศีรษะเล็กน้อยหลังได้ยา",
                @"ประเมิน Morse Fall Scale = 65 คะแนน (เสี่ยงสูง), มีแผลผ่าตัดขา, สวมชุดผู้ป่วยและมีสายน้ำเกลือ",
                @"พฤติกรรมความปลอดภัย (Fall Prevention Behavior: NOC 1909) - ผู้ป่วยและญาติปฏิบัติตามมาตรการป้องกันการพลัดตกหกล้มได้ถูกต้อง ไม่เกิดอุบัติเหตุหกล้มตลอดเวร",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"ยกไม้กั้นเตียงขึ้นทั้ง 2 ข้างตลอดเวลา และตรวจสอบให้แน่ใจว่าล็อกล้อเตียงแน่นหนาเรียบร้อย", @"all", true),
                    new NicNocActivityItem(@"ติดป้ายสัญลักษณ์แจ้งเตือน 'ระวังพลัดตกหกล้ม (Fall Risk)' ที่หัวเตียง และสวมสายรัดข้อมือสีแจ้งเตือน", @"all", true),
                    new NicNocActivityItem(@"จัดวางกริ่งเรียกพยาบาล (Call bell) และของใช้จำเป็นให้อยู่ในระยะที่ผู้ป่วยเอื้อมหยิบถึงได้สะดวก", @"all", true),
                    new NicNocActivityItem(@"ให้สุขศึกษาแก่ผู้ป่วยและญาติ: เน้นย้ำไม่ให้ลุกจากเตียงตามลำพัง และให้กดกริ่งเรียกพยาบาลช่วยเหลือทุกครั้งก่อนลุก", @"morning", true),
                    new NicNocActivityItem(@"เปิดไฟส่องสว่างนำทางในห้องพักและทางเดินไปห้องน้ำอย่างเพียงพอ ตรวจสอบพื้นที่ไม่มีน้ำเปียกหรือสิ่งกีดขวาง", @"night", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): ไม้กั้นเตียงยกขึ้นตลอดเวลา ผู้ป่วยและญาติกดกริ่งเรียกพยาบาลทุกครั้งก่อนลุก ไม่เกิดเหตุการณ์พลัดตกหกล้มในเวร"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00004",
                @"เสี่ยงต่อการติดเชื้อ (Risk for Infection)",
                @"11. Safety/Protection (ความปลอดภัย)",
                @"การติดเชื้อและการหายของแผล",
                @"มีแผลผ่าตัด, คาสายสวนปัสสาวะ, มีสายระบายเลือด (Drain), คาสายน้ำเกลือ",
                @"ผู้ป่วยบอกไม่เจ็บแผลเพิ่มขึ้น ไม่มีอาการหนาวสั่น",
                @"แผลผ่าตัดเย็บปิดด้วย Staple ยาว 10 cm, มี Redivac drain ต่อขวดสุญญากาศ, อุณหภูมิกาย 36.8 C, WBC 7,800 /uL",
                @"การควบคุมการติดเชื้อ (Infection Severity: NOC 0702) - ไม่มีไข้ (Body temp 36.5-37.4 C), แผลผ่าตัดแห้งดี ไม่มีเลือดหรือหนองซึม, สัญญาณชีพปกติ",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"ปฏิบัติตามหลักปราศจากเชื้อ (Aseptic technique) อย่างเคร่งครัดขณะเทสิ่งคัดหลั่งจากสายระบายและดูแลอุปกรณ์คาสายต่างๆ", @"all", true),
                    new NicNocActivityItem(@"สังเกตและประเมินสภาพผ้าปิดแผลและแผลผ่าตัด (เลือด/สารคัดหลั่งซึม อาการปวด บวม แดง ร้อน หรือสัญญาณติดเชื้อ) และรายงานแพทย์เมื่อพบความผิดปกติ", @"morning", true),
                    new NicNocActivityItem(@"ดูแลระบบสายระบายให้อยู่ในระบบปิดสุญญากาศ (Closed vacuum drainage) บันทึกลักษณะและปริมาณสิ่งคัดหลั่งทุกเวร", @"all", true),
                    new NicNocActivityItem(@"ดูแลทำความสะอาดรอบรอยแทงสาย IV และสาย Foley catheter ให้แห้งสะอาด ปราศจากสิ่งสกปรก", @"all", true),
                    new NicNocActivityItem(@"ดูแลให้ได้รับยาปฏิชีวนะ (Antibiotics) ทางหลอดเลือดดำตามแผนการรักษาตรงเวลาอย่างเคร่งครัด", @"all", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): แผลผ่าตัดแห้งดี ไม่มีเลือดหรือหนองซึม อุณหภูมิกาย 36.8 C สัญญาณชีพปกติ สายระบายต่อระบบปิดเรียบร้อย"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00047",
                @"เสี่ยงต่อผิวหนังถูกทำลาย / แผลกดทับ (Risk for Impaired Skin Integrity)",
                @"11. Safety/Protection (ความปลอดภัย)",
                @"ผิวหนังและแผลกดทับ",
                @"นอนนิ่งบนเตียงเป็นเวลานาน, เคลื่อนไหวร่างกายไม่ได้, มีแรงกดทับและแรงเฉือน",
                @"ผู้ป่วยบอกเมื่อยหลังและสะโพก แต่ไม่มีอาการเจ็บแสบผิวหนัง",
                @"ประเมิน Braden Scale = 13 คะแนน (เสี่ยงปานกลางถึงสูง), นอนบนเตียงตลอดเวลา, ผิวหนังแห้ง",
                @"สภาพความสมบูรณ์ของผิวหนัง (Tissue Integrity: NOC 1101) - ผิวหนังบริเวณปุ่มกระดูกไม่มีรอยแดง (Non-blanchable erythema), ไม่เกิดแผลกดทับตลอดการรักษา",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"พลิกตะแคงตัวเปลี่ยนท่าผู้ป่วยอย่างน้อยทุก 2 ชั่วโมง โดยจัดท่านอนตะแคงกึ่งหงายทำมุม 30 องศา", @"all", true),
                    new NicNocActivityItem(@"ใช้ที่นอนลมลดแรงกดทับ (Alternating pressure air mattress) และใช้หมอนนุ่มรองใต้ขารองรับส้นเท้าให้ลอยพ้นเตียง", @"all", true),
                    new NicNocActivityItem(@"ตรวจประเมินสภาพผิวหนังบริเวณปุ่มกระดูกสำคัญ (ก้นกบ, สะโพก, ส้นเท้า, หัวไหล่) ทุกเวร", @"all", true),
                    new NicNocActivityItem(@"ดูแลผิวหนังให้สะอาดและแห้งอยู่เสมอ ไม่ให้เปียกชื้นจากเหงื่อหรือสิ่งขับถ่าย ทาโลชั่นบำรุงผิว", @"all", true),
                    new NicNocActivityItem(@"กรณีพบแผลกดทับ: ประเมินระยะ ขนาด ลักษณะเนื้อเยื่อ/สารคัดหลั่ง และทำแผลกดทับ (Pressure injury dressing) ด้วยเทคนิคปลอดเชื้อตามแผนการรักษา", @"morning", false),
                    new NicNocActivityItem(@"ดูแลให้ได้รับสารอาหารและโปรตีนอย่างเพียงพอเพื่อส่งเสริมความแข็งแรงของชั้นผิวหนัง", @"morning", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): ผิวหนังบริเวณก้นกบและส้นเท้าทั้งสองข้างสีปกติ ไม่มีรอยแดง พลิกตัวสม่ำเสมอทุก 2 ชม. ไม่พบแผลกดทับ"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00086",
                @"เสี่ยงต่อระบบไหลเวียนโลหิตและเส้นประสาทส่วนปลายบกพร่อง (Risk for Peripheral Neurovascular Dysfunction)",
                @"4. Activity/Rest (กิจกรรมและการพักผ่อน)",
                @"การเคลื่อนไหวและกระดูก",
                @"กระดูกหัก, ผ่าตัดกระดูกและข้อ, ใส่เฝือก/Slab แน่น, มีอาการบวมของเนื้อเยื่อรอบรอยโรค",
                @"ผู้ป่วยบอกปลายเท้าอุ่นดี กระดิกนิ้วได้ ไม่มีอาการชาหนาหรือปวดตึงแน่นรุนแรง",
                @"หลังผ่าตัดดามกระดูกขาขวา, สวม Elastic bandage / Slab, ปลายเท้าบวมเล็กน้อย, Capillary refill 1.5 วินาที",
                @"การไหลเวียนโลหิตส่วนปลาย (Tissue Perfusion: Peripheral: NOC 0407) - ปลายเท้าสีชมพู อุ่น ชีพจรเต้นชัดเจน, กระดิกนิ้วได้ดี ไม่ชา ไม่เกิด Compartment Syndrome",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"ตรวจประเมิน CMS (Color, Motion, Sensation) และ Capillary refill time ปลายแขนขาข้างที่ผ่าตัดทุก 2-4 ชั่วโมง", @"all", true),
                    new NicNocActivityItem(@"คลำตรวจ Peripheral pulse (Dorsalis pedis / Posterior tibial) เปรียบเทียบกับข้างปกติทุกเวร", @"all", true),
                    new NicNocActivityItem(@"จัดยกอวัยวะข้างที่ผ่าตัดให้สูงกว่าระดับหัวใจ (Elevation) ด้วยหมอนหนุนเพื่อลดอาการบวมและส่งเสริมการไหลกลับของเลือดดำ", @"all", true),
                    new NicNocActivityItem(@"เฝ้าระวังอาการแสดงของ Compartment Syndrome (5 Ps: Pain, Pallor, Pulselessness, Paresthesia, Paralysis) รายงานแพทย์ทันทีหากพบ", @"all", true),
                    new NicNocActivityItem(@"ตรวจสอบผ้าพัน Elastic bandage หรือเฝือก ไม่ให้รัดแน่นจนเกินไป คลายออกทันทีหากพบอาการบวมแน่นตึง", @"all", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): CMS check ปลายเท้าขวา: สีผิวชมพู อุ่น Capillary refill 1.5 วินาที กระดิกนิ้วเท้าได้ดี ไม่มีอาการชา ชีพจรเต้นสม่ำเสมอ"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00031",
                @"การกำจัดเสมหะไม่มีประสิทธิภาพ (Ineffective Airway Clearance)",
                @"11. Safety/Protection (ความปลอดภัย)",
                @"ระบบทางเดินหายใจ",
                @"มีเสมหะเหนียวข้นในทางเดินหายใจ, ไอไม่แรงจากความปวดแผลผ่าตัด, ฤทธิ์ยาดมสลบ",
                @"ผู้ป่วยบ่นเหนื่อย ไอไม่ออก มีเสมหะติดค้างในลำคอ",
                @"ฟังปอดได้ยินเสียง Rhonchi ชายปอดทั้งสองข้าง, หายใจตื้น, อัตราการหายใจ 22 ครั้ง/นาที, SpO2 95% room air",
                @"ทางเดินหายใจโล่ง (Respiratory Status: Airway Patency: NOC 0410) - ทางเดินหายใจโล่ง ไม่มีเสียงเสมหะคั่ง, ขับเสมหะได้ดี, SpO2 ≥ 96%",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"จัดท่านอนศีรษะสูง 30-45 องศา (Semi-Fowler's position) เพื่อให้กะบังลมหย่อนตัวและปอดขยายตัวได้เต็มที่", @"all", true),
                    new NicNocActivityItem(@"สอนและกระตุ้นการไออย่างมีประสิทธิภาพ (Effective coughing) โดยใช้หมอนกอดประคองแผลผ่าตัด (Splinting) ขณะไอ", @"morning", true),
                    new NicNocActivityItem(@"ส่งเสริมและกระตุ้นการดูดเครื่องบริหารปอด (Triflow / Incentive spirometry) 10 ครั้ง/ชั่วโมง ขณะตื่น", @"morning", true),
                    new NicNocActivityItem(@"ดูแลให้ได้รับออกซิเจนตามแผนการรักษา และวัดประเมินความอิ่มตัวของออกซิเจน (SpO2) อย่างต่อเนื่อง", @"all", true),
                    new NicNocActivityItem(@"กระตุ้นให้ดื่มน้ำอุ่นอย่างเพียงพอเพื่อช่วยละลายเสมหะให้ขับออกได้ง่ายขึ้น (หากไม่มีข้อจำกัด)", @"afternoon", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): ผู้ป่วยสามารถดูด Triflow ได้ 3 ลูก และไอขับเสมหะสีขาวขุ่นออกมาได้ ฟังปอดเสียงโปร่งขึ้น SpO2 98% on room air"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00027",
                @"การขาดสมดุลสารน้ำในร่างกาย / ปริมาตรสารน้ำพร่อง (Deficient Fluid Volume)",
                @"2. Nutrition (ภาวะโภชนาการและสารน้ำ)",
                @"สารน้ำและเกลือแร่",
                @"เสียเลือดจากการผ่าตัด / เสียสารน้ำทางสายระบาย / งดน้ำและอาหาร (NPO) / รับประทานได้น้อย",
                @"ผู้ป่วยบ่นกระหายน้ำ คอแห้ง อ่อนเพลีย",
                @"ริมฝีปากแห้ง, ชีพจรเร็ว 98 bpm, BP 102/65 mmHg, เลือดออกทางสายระบาย 150 ml, ปัสสาวะออกน้อย",
                @"สมดุลสารน้ำ (Fluid Balance: NOC 0601) - สัญญาณชีพคงที่, ค่า I/O สมดุล, ปัสสาวะออก > 0.5 ml/kg/hr (> 30 ml/hr), ผิวหนังมีความตึงตัวดี",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"บันทึกปริมาณสารน้ำเข้าและออกจากร่างกายอย่างละเอียด (Intake & Output) ทุก 8 ชั่วโมง", @"all", true),
                    new NicNocActivityItem(@"ดูแลให้สารน้ำทางหลอดเลือดดำ (IV Infusion) ตามแผนการรักษา และควบคุมอัตราการหยดอย่างเคร่งครัด", @"all", true),
                    new NicNocActivityItem(@"ติดตามสัญญาณชีพและระดับความรู้สึกตัวทุก 2-4 ชั่วโมง รายงานแพทย์หาก BP ต่ำกว่า 90/60 mmHg หรือชีพจร > 110 bpm", @"all", true),
                    new NicNocActivityItem(@"ติดตามประเมินปริมาณเลือดที่ออกจากสายระบาย (Drain content) บันทึกสีและลักษณะ", @"all", true),
                    new NicNocActivityItem(@"ตรวจติดตามผลตรวจทางห้องปฏิบัติการ: Hct, Electrolytes, BUN, Cr และรายงานแพทย์ทันทีเมื่อพบค่าวิกฤต", @"morning", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): สารน้ำ IV หยดสม่ำเสมอตามแผนการรักษา ปัสสาวะออก 350 ml/8 ชม. สีเหลืองใส BP 115/72 mmHg, PR 80 bpm ไม่มีอาการหน้ามืด"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00016",
                @"การขับถ่ายปัสสาวะบกพร่อง / ปัสสาวะคั่ง (Impaired Urinary Elimination / Retention)",
                @"3. Elimination and Exchange (การขับถ่าย)",
                @"ระบบขับถ่าย",
                @"ฤทธิ์ของยาระงับความรู้สึกทางไขสันหลัง (Spinal block) / คาสายสวนปัสสาวะ / ปวดแผล",
                @"ผู้ป่วยบอกปวดตึงท้องน้อย ปัสสาวะไม่ออกหลังถอดสายสวนปัสสาวะ",
                @"คลำพบกระเพาะปัสสาวะโป่งตึงเหนือหัวเหน่า (Bladder distension), ถอด Foley catheter มาแล้ว 6 ชั่วโมง",
                @"การขับถ่ายปัสสาวะ (Urinary Elimination: NOC 0503) - สามารถขับถ่ายปัสสาวะได้เองภายใน 6-8 ชั่วโมงหลังถอดสายสวน, ปัสสาวะออกคล่อง ไม่มีปัสสาวะคั่งค้าง",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"ดูแลความสะอาดและการระบายของสายสวนปัสสาวะ Foley catheter ให้ไหลสะดวก ไม่หักพับงอ ถุงอยู่ต่ำกว่ากระเพาะปัสสาวะ", @"all", true),
                    new NicNocActivityItem(@"ภายหลังถอดสายสวนปัสสาวะ: กระตุ้นให้ผู้ป่วยลุกปัสสาวะภายใน 6-8 ชั่วโมง", @"morning", true),
                    new NicNocActivityItem(@"ตรวจคลำบริเวณท้องน้อยเพื่อประเมินภาวะกระเพาะปัสสาวะโป่งตึง (Bladder distension)", @"all", true),
                    new NicNocActivityItem(@"แนะนำเทคนิคกระตุ้นการขับถ่ายปัสสาวะ เช่น การเปิดน้ำไหล, การประคบอุ่นบริเวณท้องน้อย, การลุกนั่งปัสสาวะในท่าปกติ", @"afternoon", true),
                    new NicNocActivityItem(@"ปรึกษาแพทย์เพื่อทำการสวนปัสสาวะทิ้ง (In-and-out catheterization) หากไม่สามารถปัสสาวะได้เองเกิน 8 ชั่วโมง", @"all", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): ผู้ป่วยสามารถปัสสาวะได้เองหลังถอดสายสวน ปัสสาวะออก 400 ml สีเหลืองใส ไม่ปวดตึงท้องน้อย"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00011",
                @"ท้องผูก / เสี่ยงต่อท้องผูก (Constipation / Risk for Constipation)",
                @"3. Elimination and Exchange (การขับถ่าย)",
                @"ระบบขับถ่าย",
                @"การนอนนิ่งบนเตียงลดการเคลื่อนไหว / ผลข้างเคียงของยาแก้ปวดกลุ่ม Opioids / รับประทานอาหารและน้ำลดลง",
                @"ผู้ป่วยบอกไม่ได้ถ่ายอุจจาระมา 3 วัน รู้สึกอึดอัดแน่นท้อง",
                @"ท้องอืดเล็กน้อย ฟัง Bowel sound ได้ยินเบาลง (3-4 ครั้ง/นาที), ได้รับยา Morphine/Tramadol บรรเทาปวด",
                @"การขับถ่ายอุจจาระ (Bowel Elimination: NOC 0501) - ขับถ่ายอุจจาระนิ่มอย่างน้อยวันเว้นวัน สบายท้อง ไม่ต้องออกแรงเบ่งรุนแรง",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"ประเมินและบันทึกประวัติการขับถ่ายอุจจาระ ความถี่ ลักษณะ และอาการแน่นอึดอัดท้องทุกเวร", @"all", true),
                    new NicNocActivityItem(@"ฟังเสียงการเคลื่อนไหวของลำไส้ (Bowel sound) ทุกเวร", @"all", true),
                    new NicNocActivityItem(@"แนะนำให้ดื่มน้ำอุ่นอย่างน้อย 2,000 ml/วัน (หากไม่มีข้อห้าม) และรับประทานอาหารที่มีกากใยสูง", @"morning", true),
                    new NicNocActivityItem(@"ส่งเสริมการเคลื่อนไหวร่างกาย การพลิกตัว และการลุกเดินเท่าที่ผู้ป่วยทนได้เพื่อกระตุ้นการบีบตัวของลำไส้", @"morning", true),
                    new NicNocActivityItem(@"ดูแลให้ยาระบาย (Laxatives) หรือเหน็บยาตามแผนการรักษาของแพทย์", @"night", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): ได้รับยาระบายตามแผนการรักษา ผู้ป่วยถ่ายอุจจาระนิ่มสีน้ำตาล 1 ครั้ง ท้องยุบลง สบายตัวขึ้น"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00146",
                @"ความวิตกกังวล (Anxiety)",
                @"9. Coping/Stress Tolerance (การเผชิญความเครียด)",
                @"จิตสังคมและความรู้",
                @"ความกลัวการผ่าตัด / ความกลัวความพิการ / สภาพแวดล้อมโรงพยาบาลที่ไม่คุ้นเคย",
                @"ผู้ป่วยบ่นกังวล กลัวการผ่าตัด กลัวไม่ฟื้น กลัวเดินไม่ได้เหมือนเดิม",
                @"สีหน้ากระวนกระวาย มือเย็น เหงื่อซึม นอนไม่หลับ ชีพจร 96 bpm",
                @"การควบคุมความวิตกกังวล (Anxiety Level: NOC 1402) - ผู้ป่วยมีสีหน้าสงบลง สามารถบอกความรู้สึกและผ่อนคลายความวิตกกังวลได้ สัญญาณชีพคงที่",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"สร้างสัมพันธภาพที่ดี รับฟังความรู้สึกและความกังวลของผู้ป่วยด้วยความเข้าใจและไม่ตัดสิน", @"all", true),
                    new NicNocActivityItem(@"อธิบายขั้นตอนการผ่าตัด การให้ยาระงับความรู้สึก และการดูแลหลังผ่าตัดด้วยคำพูดที่เข้าใจง่าย", @"morning", true),
                    new NicNocActivityItem(@"เปิดโอกาสให้ผู้ป่วยและญาติซักถามข้อสงสัยและให้ข้อมูลที่ถูกต้องตามความเป็นจริง", @"all", true),
                    new NicNocActivityItem(@"แนะนำและฝึกเทคนิคการผ่อนคลาย (Deep breathing, Guided imagery, ดนตรีบำบัด)", @"afternoon", true),
                    new NicNocActivityItem(@"จัดสิ่งแวดล้อมให้เงียบสงบ ลดเสียงรบกวนเพื่อให้ผู้ป่วยได้นอนหลับพักผ่อนอย่างเต็มที่", @"night", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): ผู้ป่วยมีสีหน้ายิ้มแย้มขึ้น บอกว่าเข้าใจขั้นตอนการรักษาและคลายความกังวลลง นอนหลับพักผ่อนได้ดี"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00126",
                @"พร่องความรู้ในการดูแลตนเอง (Deficient Knowledge)",
                @"5. Perception/Cognition (การรับรู้และความรู้)",
                @"จิตสังคมและความรู้",
                @"ขาดประสบการณ์การผ่าตัด / ไม่คุ้นเคยกับการดูแลแผลและข้อจำกัดการเคลื่อนไหวที่บ้าน",
                @"ผู้ป่วยและญาติถามบ่อยเรื่องกลับบ้านทำอะไรได้บ้าง ไม่แน่ใจเรื่องการกินยาและการดูแลแผลผ่าตัด",
                @"ผู้ป่วยกำลังจะจำหน่ายออกจากโรงพยาบาล (D/C), มีแผลผ่าตัดและอุปกรณ์ช่วยพยุง",
                @"ความรู้: ขั้นตอนและการดูแลหลังการรักษา (Knowledge: Treatment Regimen: NOC 1813) - ผู้ป่วยและญาติอธิบายและสาธิตการดูแลตนเอง การกินยา และข้อห้ามได้ถูกต้อง",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"ให้คำแนะนำและแจกเอกสารคู่มือการปฏิบัติตัวหลังผ่าตัด (การดูแลแผล, การหลีกเลี่ยงการโดนน้ำ)", @"morning", true),
                    new NicNocActivityItem(@"แนะนำข้อห้ามเฉพาะโรค เช่น ท่าทางที่ห้ามทำหลังผ่าตัดเปลี่ยนข้อสะโพกเทียม (ห้ามงอสะโพก > 90 องศา, ห้ามนั่งไขว่ห้าง)", @"morning", true),
                    new NicNocActivityItem(@"อธิบายการรับประทานยาอย่างต่อเนื่องตามแพทย์สั่ง และเน้นย้ำอาการผิดปกติที่ต้องมาพบแพทย์ทันทีก่อนวันนัด", @"morning", true),
                    new NicNocActivityItem(@"เปิดโอกาสให้ผู้ป่วยและญาติได้ฝึกสาธิตย้อนกลับ (Teach-back method)", @"afternoon", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): ผู้ป่วยและญาติสามารถบอกข้อห้ามหลังผ่าตัดและสาธิตการบริหารกล้ามเนื้อได้อย่างถูกต้อง พร้อมกลับบ้าน"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00095",
                @"แบบแผนการนอนหลับแปรปรวน (Disturbed Sleep Pattern)",
                @"4. Activity/Rest (กิจกรรมและการพักผ่อน)",
                @"ความปวดและการบรรเทา",
                @"ความปวดแผล / เสียงรบกวนในหอผู้ป่วย / การวัดสัญญาณชีพในเวลากลางคืน / แสงไฟ",
                @"ผู้ป่วยบ่นนอนไม่หลับ หลับๆ ตื่นๆ ทั้งคืน ตื่นมาแล้วรู้สึกเพลีย",
                @"ตาโรย อ่อนล้า หาวบ่อย มีอาการง่วงซึมในเวลากลางวัน",
                @"การนอนหลับ (Sleep: NOC 0004) - นอนหลับได้ต่อเนื่องอย่างน้อย 6-8 ชั่วโมงในเวลากลางคืน ตื่นมาสดชื่น ไม่อ่อนเพลีย",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"จัดกิจกรรมการพยาบาลและการให้ยาให้รวมเป็นช่วงเวลาเดียวกัน (Clustering care) เพื่อลดการรบกวนผู้ป่วยในเวลากลางคืน", @"night", true),
                    new NicNocActivityItem(@"ปรับหรี่แสงไฟในห้องพักผู้ป่วย ปิดประตู และควบคุมระดับเสียงรบกวนจากอุปกรณ์และบุคลากร", @"night", true),
                    new NicNocActivityItem(@"จัดท่านอนที่สบาย หนุนหมอนประคองอวัยวะข้างที่ผ่าตัดเพื่อลดอาการปวดรบกวนการนอน", @"night", true),
                    new NicNocActivityItem(@"ให้ยาบรรเทาปวดก่อนเวลานอนตามแผนการรักษาเพื่อให้ผู้ป่วยพักผ่อนได้อย่างสุขสบาย", @"night", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): จัดสิ่งแวดล้อมเงียบสงบ ผู้ป่วยนอนหลับได้ต่อเนื่องตั้งแต่ 23:00 - 05:30 น. ตื่นมาสดชื่นดี"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00134",
                @"คลื่นไส้ อาเจียน (Nausea / Vomiting)",
                @"12. Comfort (ความสุขสบาย)",
                @"ความปวดและการบรรเทา",
                @"ฤทธิ์ของยาดมสลบ / ยาแก้ปวดกลุ่ม Opioids / การระคายเคืองของเยื่อบุกระเพาะอาหาร",
                @"ผู้ป่วยบ่นพะอืดพะอม คลื่นไส้ อยากอาเจียน",
                @"สีหน้าซีด มีอาการขย้อน อาเจียนเป็นเศษอาหาร/น้ำลาย 100 ml",
                @"การควบคุมอาการคลื่นไส้อาเจียน (Nausea & Vomiting Severity: NOC 2106) - อาการคลื่นไส้ลดลง ไม่มีอาการอาเจียน สามารถจิบน้ำ/รับประทานอาหารเหลวได้",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"ประเมินความถี่ ความรุนแรงของอาการคลื่นไส้ และปริมาณลักษณะของสิ่งขับถ่ายที่อาเจียน", @"all", true),
                    new NicNocActivityItem(@"ให้การดูแลและช่วยเหลือขณะอาเจียน จัดให้นอนตะแคงหน้าเพื่อป้องกันการสำลัก (Aspiration prevention)", @"all", true),
                    new NicNocActivityItem(@"ดูแลบ้วนปากทำความสะอาดช่องปากหลังอาเจียนเพื่อลดกลิ่นและรสชาติไม่พึงประสงค์", @"all", true),
                    new NicNocActivityItem(@"ให้ยาแก้อาเจียน (Antiemetic) เช่น Ondansetron / Dimenhydrinate ตามแผนการรักษาของแพทย์", @"all", true),
                    new NicNocActivityItem(@"แนะนำให้จิบน้ำอุ่นทีละน้อย และหลีกเลี่ยงอาหารที่มีกลิ่นฉุนหรือมันเยิ้ม", @"morning", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): หลังได้รับยาแก้อาเจียน 30 นาที ผู้ป่วยบอกอาการคลื่นไส้ทุเลาลง สามารถจิบน้ำอุ่นได้ ไม่มีการอาเจียนซ้ำ"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00032",
                @"แบบแผนการหายใจไม่มีประสิทธิภาพ (Ineffective Breathing Pattern)",
                @"4. Activity/Rest (กิจกรรมและการพักผ่อน)",
                @"ระบบทางเดินหายใจ",
                @"ความปวดแผลบริเวณทรวงอก/หน้าท้อง / กล้ามเนื้อช่วยหายใจอ่อนแรง / ผลข้างเคียงยาระงับประสาท",
                @"หายใจตื้น หายใจเหนื่อย กลัวปวดเวลาหายใจลึก",
                @"อัตราการหายใจเร็ว 24 ครั้ง/นาที หายใจตื้น ใช้กล้ามเนื้อหน้าอกช่วยหายใจ SpO2 93%",
                @"สถานะการหายใจ (Respiratory Status: NOC 0415) - อัตราและจังหวะการหายใจสม่ำเสมอ (RR 16-20 bpm), ไม่ใช้กล้ามเนื้อช่วยหายใจ, SpO2 ≥ 96%",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"จัดท่านอนศีรษะสูง 45-60 องศา เพื่อเพิ่มปริมาตรช่องอกให้ปอดขยายตัวได้เต็มที่", @"all", true),
                    new NicNocActivityItem(@"ให้การดูแลระงับความปวดให้เพียงพอก่อนฝึกการหายใจลึก เพื่อให้ผู้ป่วยหายใจได้เต็มที่โดยไม่เจ็บแผล", @"all", true),
                    new NicNocActivityItem(@"สอนการหายใจลึกช้าๆ (Pursed-lip breathing & Deep breathing exercises)", @"morning", true),
                    new NicNocActivityItem(@"ให้ออกซิเจนแคนนูลาตามแผนการรักษา และวัด SpO2 ทุก 2-4 ชั่วโมง", @"all", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): จัดท่านอนศีรษะสูง ผู้ป่วยหายใจลึกได้ดีขึ้น อัตราการหายใจ 18 ครั้ง/นาที สม่ำเสมอ SpO2 99% on O2 cannula 3 LPM"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00206",
                @"เสี่ยงต่อภาวะเลือดออก (Risk for Bleeding)",
                @"11. Safety/Protection (ความปลอดภัย)",
                @"ความปลอดภัยของผู้ป่วย",
                @"แผลผ่าตัดใหญ่, ได้รับยาต้านการแข็งตัวของเลือด (Anticoagulants / LMWH / Warfarin), เกล็ดเลือดต่ำ",
                @"ผู้ป่วยบอกไม่มีอาการหน้ามืด วิงเวียน หรือใจสั่น",
                @"ผ่าตัดเปลี่ยนข้อเทียม, ได้รับยา Clexane ฉีดใต้ผิวหนัง, มีสายระบายเลือด",
                @"การควบคุมการสูญเสียเลือด (Blood Loss Severity: NOC 0413) - ไม่มีภาวะเลือดออกผิดปกติ, เลือดในสายระบายลดลงเรื่อยๆ, Hct/Hb คงที่",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"สังเกตและตรวจดูผ้าปิดแผลผ่าตัดว่ามีเลือดสดซึมเปื้อนหรือไม่ บันทึกขนาดรอยซึม", @"all", true),
                    new NicNocActivityItem(@"ตรวจวัดปริมาณเลือดในสายระบายสุญญากาศทุก 4-8 ชั่วโมง รายงานแพทย์ทันทีหากออก > 100 ml/hr ติดต่อกัน 2 ชม.", @"all", true),
                    new NicNocActivityItem(@"สังเกตอาการแสดงของภาวะเลือดออกภายใน: ความดันโลหิตตก, ชีพจรเต้นเร็วและเบา, เหงื่อแตก ตัวเย็น, หน้ามืด", @"all", true),
                    new NicNocActivityItem(@"ติดตามผลแล็บ CBC (Hb, Hct, Platelet count) และ Coagulogram (PT, PTT, INR)", @"morning", true),
                    new NicNocActivityItem(@"หลีกเลี่ยงกิจกรรมที่อาจก่อให้เกิดการบาดเจ็บหรือแผลช้ำ", @"all", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): แผลผ่าตัดไม่มีเลือดซึม เลือดออกในสายระบาย 40 ml/8 ชม. สีแดงจาง สัญญาณชีพคงที่ BP 120/75 mmHg, PR 76 bpm"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00173",
                @"เสี่ยงต่อความสับสนเฉียบพลัน (Risk for Acute Confusion / Delirium)",
                @"5. Perception/Cognition (การรับรู้และความรู้)",
                @"จิตสังคมและความรู้",
                @"ผู้สูงอายุหลังผ่าตัด, ได้รับยาระงับความรู้สึก, ความไม่สมดุลของเกลือแร่, นอนไม่หลับ",
                @"ญาติบอกผู้ป่วยจำชื่อลูกหลานได้ แต่ช่วงค่ำๆ เริ่มถามซ้ำๆ ว่าอยู่ที่ไหน",
                @"อายุ > 70 ปี, หลังผ่าตัดกระดูกสะโพกหัก, มีประวัติสับสนช่วงกลางคืน (Sundowning)",
                @"ความสามารถในการรับรู้และสติสัมปชัญญะ (Cognition: NOC 0900) - รู้สติ รู้กาลเวลา สถานที่ และบุคคล (Oriented to time, place, person)",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"ประเมินระดับความรู้สึกตัวและการรับรู้สติสัมปชัญญะ (Orientation to time, place, person) ทุกเวร", @"all", true),
                    new NicNocActivityItem(@"พูดคุยบอกวัน เวลา สถานที่ และบุคคลให้ผู้ป่วยรับทราบเป็นระยะ (Re-orientation)", @"morning", true),
                    new NicNocActivityItem(@"จัดให้มีแสงสว่างในเวลากลางวัน และลดแสงสว่างในเวลากลางคืนเพื่อคงวงจรการตื่น-หลับปกติ", @"all", true),
                    new NicNocActivityItem(@"สนับสนุนให้มีญาติหรือผู้ดูแลที่คุ้นเคยอยู่ข้างเตียงเพื่อช่วยสร้างความอบอุ่นใจ", @"all", true),
                    new NicNocActivityItem(@"ตรวจสอบความปลอดภัย จัดของมีคมและสายระบายให้อยู่ในตำแหน่งที่ปลอดภัย ไม่ดึงรั้ง", @"all", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): ผู้ป่วยตื่นดี พูดคุยตอบคำถามรู้เรื่อง จำญาติและพยาบาลได้ ไม่มีอาการเอะอะโวยวายหรือดึงสายน้ำเกลือ"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00195",
                @"เสี่ยงต่อความไม่สมดุลของเกลือแร่ในร่างกาย (Risk for Electrolyte Imbalance)",
                @"2. Nutrition (ภาวะโภชนาการและสารน้ำ)",
                @"สารน้ำและเกลือแร่",
                @"ได้รับยาขับปัสสาวะ, เสียสารน้ำทางสายระบาย, งดอาหารนาน, โรคไตเรื้อรัง, ท้องเสีย/อาเจียน",
                @"ผู้ป่วยบอกไม่มีอาการใจสั่น ไม่มีอาการชาตามปลายมือปลายเท้า",
                @"ผล K = 3.2 mEq/L (Hypokalemia), Na = 133 mEq/L, มีสายระบายทางเดินอาหาร",
                @"สมดุลของอิเล็กโทรไลต์และกรดด่าง (Electrolyte & Acid/Base Balance: NOC 0606) - ค่าผลเลือด Na, K, Cl, Ca อยู่ในเกณฑ์ปกติ ไม่มีอาการกล้ามเนื้ออ่อนแรงหรือหัวใจเต้นผิดจังหวะ",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"เฝ้าระวังอาการแสดงของเกลือแร่ผิดปกติ เช่น กล้ามเนื้อกระตุก อ่อนแรง ชา หัวใจเต้นผิดจังหวะ ท้องอืด", @"all", true),
                    new NicNocActivityItem(@"ดูแลให้ได้รับเกลือแร่ทดแทนทางหลอดเลือดดำ (เช่น KCL in IV fluid) ตามแผนการรักษาของแพทย์อย่างเคร่งครัด", @"all", true),
                    new NicNocActivityItem(@"ตรวจสอบอัตราการหยดของ IV ไม่ให้เร็วเกินขนาดที่กำหนด เพื่อความปลอดภัยของหัวใจ", @"all", true),
                    new NicNocActivityItem(@"ตรวจติดตามผลตรวจระดับเกลือแร่ในเลือดซ้ำตามแผนการรักษา", @"morning", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): สารน้ำผสม KCL หยดตามแผนการรักษา ผู้ป่วยไม่มีอาการกล้ามเนื้ออ่อนแรง สัญญาณชีพปกติ ติดตามผลเลือดซ้ำตามนัด"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00026",
                @"ภาวะปริมาตรสารน้ำคั่งเกิน (Excess Fluid Volume)",
                @"2. Nutrition (ภาวะโภชนาการและสารน้ำ)",
                @"สารน้ำและเกลือแร่",
                @"การทำงานของหัวใจหรือไตลดลง / ได้รับสารน้ำทางหลอดเลือดดำปริมาณมากเกิน",
                @"ผู้ป่วยบ่นแน่นอึดอัด หายใจไม่เต็มอิ่มเวลาเอนตัวนอนราบ",
                @"มีอาการบวมกดบุ๋ม (Pitting edema 2+) บริเวณขาทั้งสองข้าง, หายใจเหนื่อยหอบ, ฟังปอดได้ยิน Crepitation ชายปอด, I/O positive +1,200 ml",
                @"ภาวะสารน้ำเกิน (Fluid Overload Severity: NOC 0603) - ไม่มีอาการบวมกดบุ๋ม, ฟังปอดไม่มีเสียง Crepitation, หายใจปกติ SpO2 ≥ 96%",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"ประเมินอาการบวมกดบุ๋ม (Pitting edema) และฟังเสียงปอดทุกเวร", @"all", true),
                    new NicNocActivityItem(@"บันทึกปริมาณน้ำเข้า-ออก (I/O) อย่างเคร่งครัด ชั่งน้ำหนักตัวทุกเช้า", @"all", true),
                    new NicNocActivityItem(@"ควบคุมปริมาณการดื่มน้ำและจำกัดอัตราการให้สารน้ำทาง IV ตามคำสั่งแพทย์อย่างเข้มงวด", @"all", true),
                    new NicNocActivityItem(@"ดูแลให้ยาขับปัสสาวะ (Diuretic) ตามแผนการรักษา และสังเกตปริมาณปัสสาวะที่ออก", @"morning", true),
                    new NicNocActivityItem(@"จัดท่านอนศีรษะสูง 45 องศาเพื่อลดแรงต้านในปอดและช่วยให้หายใจได้สะดวกขึ้น", @"all", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): ได้รับยา Lasix 40 mg IV ปัสสาวะออก 800 ml ใน 2 ชม. อาการเหนื่อยลดลง ฟังปอดเสียงใสขึ้น SpO2 98% on room air"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00214",
                @"ความไม่สุขสบายในผู้ป่วยระยะประคับประคอง (Impaired Comfort / Palliative Care)",
                @"12. Comfort (ความสุขสบาย)",
                @"ความปวดและการบรรเทา",
                @"โรคมะเร็งระยะลุกลาม / ความเจ็บปวดจากพยาธิสภาพของโรค / หายใจลำบาก / อ่อนล้า",
                @"ผู้ป่วยบ่นเหนื่อย อ่อนเพลีย ปวดกระดูก ไม่สบายตัว อยากพักผ่อน",
                @"นอนบนเตียง รูปร่างซูบผอม หายใจเหนื่อย มีอาการกระสับกระส่าย",
                @"สถานะความสุขสบาย (Comfort Status: NOC 2008) - ผู้ป่วยมีความสุขสบาย สีหน้าสงบ ปราศจากความเจ็บปวดรุนแรง หายใจราบเรียบขึ้น",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"ประเมินอาการรบกวนความสุขสบาย (Pain, Dyspnea, Fatigue, Nausea) อย่างสม่ำเสมอ", @"all", true),
                    new NicNocActivityItem(@"ให้ยาบรรเทาปวดและยาขยายหลอดลม/ลดอาการหอบเหนื่อย (Morphine / Bronchodilator) ตามแผนการรักษา", @"all", true),
                    new NicNocActivityItem(@"เช็ดตัว ดูแลสุขวิทยาส่วนบุคคล พลิกตัวอย่างนุ่มนวล และประคองด้วยหมอนหนุนเพื่อความสุขสบาย", @"all", true),
                    new NicNocActivityItem(@"เปิดโอกาสและสนับสนุนให้ครอบครัวได้อยู่ดูแลเคียงข้างอย่างใกล้ชิด", @"all", true),
                    new NicNocActivityItem(@"จัดสิ่งแวดล้อมให้สงบ อากาศถ่ายเทสะดวก และเปิดดนตรี/สวดมนต์ตามความเชื่อของผู้ป่วย", @"night", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): หลังให้การพยาบาล ผู้ป่วยนอนหลับพักผ่อนได้ สีหน้าสงบ ลมหายใจสม่ำเสมอ ญาติได้อยู่ดูแลข้างเตียงด้วยความสบายใจ"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00311",
                @"การฟื้นฟูสภาพและสมรรถภาพทางกายในผู้ป่วยโรคหลอดเลือดสมอง (Stroke Rehabilitation & Functional Recovery)",
                @"4. Activity/Rest (กิจกรรมและการพักผ่อน)",
                @"ระบบประสาทและสมอง",
                @"ความบกพร่องของระบบประสาทสั่งการ (Motor deficit) จากเนื้อสมองขาดเลือดหรือมีเลือดออกในสมอง, แขนขาอ่อนแรงครึ่งซีก (Hemiparesis/Hemiplegia), ภาวะเกร็งของกล้ามเนื้อ (Spasticity), และการสูญเสียการรับความรู้สึก",
                @"ผู้ป่วยและญาติบอกว่า แขนขาข้างที่มีอาการขยับไม่ได้/ยกไม่ขึ้น พลิกตัวลำบาก กลืนน้ำแล้วสำลัก กลัวว่าจะกลับมาเดินไม่ได้ กังวลเรื่องการเป็นภาระของครอบครัว",
                @"ผู้ป่วย Stroke มี Motor power แขนขาข้างซ้าย/ขวา Grade 1-2, ปากเบี้ยว สื่อสารไม่คล่อง (Dysphasia), มีข้อจำกัดในการเคลื่อนไหวบนเตียง Barthel ADL Index < 5 คะแนน (พึ่งพาผู้อื่นทั้งหมด), เสี่ยงต่อข้อไหล่หลุดหลวม (Shoulder subluxation) และปลายเท้าตก (Foot drop)",
                @"การฟื้นฟูสมรรถภาพระบบประสาท (Neuro-rehabilitation & Mobility: NOC 0208 / NOC 0909) - แขนขาข้างที่อ่อนแรงได้รับการจัดท่าถูกต้อง (Functional position) ไม่เกิดภาวะแทรกซ้อน (ข้อติดแข็ง, แผลกดทับ, หัวไหล่หลุดหลวม), สามารถพลิกตะแคงตัวและฝึกนั่งทรงตัวข้างเตียงได้, กลืนอาหารปลอดภัยไม่สำลัก",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"จัดท่าแขนขาข้างที่อ่อนแรงให้อยู่ในท่าที่พร้อมทำงาน (Functional position) หนุนหมอนใต้ต้นแขนและมือเพื่อป้องกันข้อไหล่หลุดหลวม (Shoulder subluxation) และจัดปลายเท้าตั้งฉาก 90 องศาเพื่อป้องกันปลายเท้าตก (Foot drop)", @"all", true),
                    new NicNocActivityItem(@"ทำและสอนญาติทำกายภาพบำบัดฟื้นฟูข้อต่อโดยขยับแขนขาทุกข้ออย่างนุ่มนวล (Passive ROM exercises) อย่างน้อยวันละ 2-3 รอบ รอบละ 10-15 ครั้ง เพื่อป้องกันข้อติดแข็งและกระตุ้นการไหลเวียนโลหิต", @"morning", true),
                    new NicNocActivityItem(@"กระตุ้นและฝึกการพลิกตะแคงตัวบนเตียงทุก 2 ชั่วโมง (Bed mobility) ฝึกการใช้มือข้างดีช่วยพยุงมือข้างที่อ่อนแรง (Bobath concept) และฝึกการยกก้น (Bridging exercise) เตรียมพร้อมสำหรับการลุกนั่ง", @"all", true),
                    new NicNocActivityItem(@"ประเมินความสามารถในการกลืน (Swallowing assessment / Water swallow test) ก่อนให้อาหาร/น้ำ จัดท่านั่งตัวตรง 90 องศา ก้มคอเล็กน้อย (Chin tuck) ขณะกลืน และดูแลอาหารดัดแปลงตามระดับการกลืนเพื่อป้องกันการสำลักลงปอด (Aspiration pneumonia)", @"morning", true),
                    new NicNocActivityItem(@"ประสานงานร่วมกับทีมสหสาขาวิชาชีพ (นักกายภาพบำบัด นักกิจกรรมบำบัด และแพทย์เวชศาสตร์ฟื้นฟู) เพื่อวางแผนฟื้นฟูสมรรถภาพร่างกาย การทรงตัว และการฝึกพูด (Speech therapy)", @"afternoon", true),
                    new NicNocActivityItem(@"ให้กำลังใจ เสริมสร้างแรงจูงใจในการฟื้นฟูสภาพ แนะนำญาติให้มีส่วนร่วมในการทำกิจกรรมบำบัด และจัดสิ่งแวดล้อมเพื่อป้องกันอุบัติเหตุพลัดตกเตียง", @"night", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): แขนขาข้างที่อ่อนแรงได้รับการจัดท่า Functional position ถูกต้อง ปลายเท้าไม่ตก ไหล่ไม่หลุดหลวม สามารถฝึกทำ Passive ROM ได้ครบทุกข้อ ไม่มีข้อติดแข็ง เริ่มฝึกพลิกตัวและยกก้นบนเตียงได้ รับประทานอาหารทางสาย/อาหารดัดแปลงได้โดยไม่มีอาการสำลัก"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00205",
                @"การดูแลหลังได้รับสารทึบแสงและรังสีวินิจฉัย/รักษา (Post-Contrast Media & Radiation Nursing Care)",
                @"11. Safety/Protection (ความปลอดภัย)",
                @"หัตถการและรังสีวิทยา",
                @"การได้รับสารทึบแสงทางหลอดเลือดดำหรือแดง (Intravascular iodinated contrast media) ในการตรวจ CT Scan / Angiography / Interventional Radiology และผลข้างเคียงจากรังสีวินิจฉัย/รังสีรักษา",
                @"ผู้ป่วยบ่นร้อนวูบวาบตามร่างกาย คลื่นไส้ มีอาการคันตามผิวหนัง หรือบ่นปวดแสบตึงบริเวณที่ฉีดสารทึบแสง/หลอดเลือดดำ",
                @"ผู้ป่วยเพิ่งกลับจากการตรวจทางรังสีวิทยาที่ใช้สารทึบแสง (Contrast-enhanced CT / CAG / PTA / Embolization), มีรอยฉีดสารทึบแสงที่แขน/รอยเจาะหลอดเลือด (Puncture site), ผลเลือดเดิม Scr... mg/dL, eGFR... mL/min, V/S: BP 124/78 mmHg, PR 82 bpm, SpO2 98%",
                @"การทำงานของไตและปฏิกิริยาหลังได้รับสารทึบแสง/รังสี (Renal Function & Contrast Safety: NOC 0504 / NOC 1902) - ไม่เกิดภาวะไตวายเฉียบพลันจากสารทึบแสง (CIN), Urine output > 0.5-1 mL/kg/hr, ไม่เกิดปฏิกิริยาแพ้สารทึบแสงรุนแรง (Anaphylactoid reaction), บริเวณที่ฉีดสารทึบแสงไม่มีการรั่วซึม (Extravasation)",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"ประเมินและติดตามสัญญาณชีพแรกรับกลับจากห้องรังสีวินิจฉัย/ห้องปฏิบัติการสวนหลอดเลือด และตรวจวัดซ้ำทุก 1-2 ชั่วโมง สังเกตอาการแพ้สารทึบแสง (ผื่นลมพิษ, ตาบวม, แน่นหน้าอก, หายใจมีเสียงหวีด Stridor)", @"all", true),
                    new NicNocActivityItem(@"ส่งเสริมและกระตุ้นการขับสารทึบแสงออกจากร่างกาย (Contrast clearance) โดยดูแลให้สารน้ำทางหลอดเลือดดำ (IV 0.9% NSS / Acetar 1-1.5 mL/kg/hr) ตามแผนการรักษา และกระตุ้นให้ผู้ป่วยดื่มน้ำเปล่ามากๆ 1,500 - 2,000 mL ใน 24 ชั่วโมงแรก (หากไม่มีข้อจำกัดเรื่องโรคหัวใจหรือไตวาย)", @"morning", true),
                    new NicNocActivityItem(@"บันทึกและติดตามปริมาณน้ำเข้า-ออกอย่างเคร่งครัด (Strict I/O) โดยติดตาม Urine output ทุกชั่วโมงหรือทุกเวร (เป้าหมาย ≥ 0.5 mL/kg/hr หรือ > 50 mL/hr) และสังเกตสี/ลักษณะของปัสสาวะ", @"all", true),
                    new NicNocActivityItem(@"ตรวจประเมินตำแหน่งที่ฉีดสารทึบแสงทางหลอดเลือดดำ (IV site) สังเกตอาการบวม แดง ร้อน ปวดตึง หากสงสัยสารทึบแสงรั่วออกนอกหลอดเลือด (Extravasation) ให้หยุดให้สารน้ำทันที ยกแขนสูง ประคบเย็น และรายงานแพทย์", @"all", true),
                    new NicNocActivityItem(@"เฝ้าระวังผลการตรวจการทำงานของไต (Serum Creatinine & eGFR) ซ้ำใน 48-72 ชั่วโมงหลังได้รับสารทึบแสง เพื่อคัดกรองภาวะ Contrast-Induced Nephropathy (CIN)", @"afternoon", true),
                    new NicNocActivityItem(@"สังเกตและบันทึกอาการข้างเคียงทางรังสี (คลื่นไส้ อาเจียน อ่อนเพลีย) จัดท่าศีรษะสูงป้องกันการสำลัก ดูแลให้ยาแก้อาเจียน (Antiemetic) ตามแผนการรักษา และให้ผู้ป่วยนอนหลับพักผ่อนอย่างเพียงพอ", @"night", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): ผู้ป่วยไม่มีอาการแพ้สารทึบแสง ไม่มีผื่นหรือหายใจขัด สัญญาณชีพคงที่ ปัสสาวะออกดีต่อเนื่อง > 60 mL/hr สีเหลืองใส ตำแหน่งที่ฉีดสารทึบแสงปกติ ไม่บวม ไม่มีการรั่วซึม แขนขาอุ่นดี รับประทานน้ำและอาหารได้"
            ));
            // === หมวด "เวชศาสตร์ฟื้นฟู" (4 แผนการพยาบาล) ===
            list.Add(new NicNocDiagnosisItem(
                @"00103",
                @"การกลืนบกพร่องและเสี่ยงต่อการสำลัก (Impaired Swallowing / Dysphagia Rehabilitation)",
                @"2. Nutrition (ภาวะโภชนาการและสารน้ำ)",
                @"เวชศาสตร์ฟื้นฟู",
                @"ความบกพร่องของระบบประสาทควบคุมการกลืน (Stroke/TBI/Parkinson), กล้ามเนื้อคอหอยอ่อนแรง, การลดลงของ Gag/Cough reflex หรือภาวะหลังถอดท่อช่วยหายใจ",
                @"ผู้ป่วยบอกว่ากลืนน้ำหรืออาหารลำบาก รู้สึกติดคอ มีอาการไอหรือสำลักเวลาดื่มน้ำ น้ำลายไหลซึมมุมปาก",
                @"ประเมินการกลืนข้างเตียง (Bedside Swallow Screen) พบไอ/เสียงพร่าเปียก (Wet/gurgly voice) หลังกลืนน้ำ, มีเศษอาหารค้างในกระพุ้งแก้ม (Pocketing), SpO2 ลดลงขณะกลืน, เสี่ยงต่อปอดอักเสบจากการสำลัก",
                @"ความสามารถในการกลืนและการป้องกันการสำลัก (Swallowing Status: NOC 1010 / Aspiration Prevention: NOC 1918) - ผู้ป่วยสามารถกลืนอาหารดัดแปลงระดับ IDDSI ที่เหมาะสมได้ปลอดภัย ไม่มีอาการไอ/สำลักหรือเสียงพร่าหลังกลืน, SpO2 ≥ 95%, ปอดไม่มีเสียงผิดปกติ และได้รับสารอาหาร/น้ำเพียงพอ",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"ประเมินความพร้อมและความสามารถในการกลืนข้างเตียง (Bedside Swallow Screen / Water Swallow Test) จัดอาหารดัดแปลงและสารเพิ่มความหนืด (Food thickener) ตามระดับมาตรฐาน IDDSI และฝึกท่ากลืนปลอดภัย (Chin tuck / ก้มคางชิดอก)", @"morning", true),
                    new NicNocActivityItem(@"จัดท่านั่งศีรษะและลำตัวตั้งตรง 90 องศาตลอดขณะรับประทานอาหารและคงท่าไว้อย่างน้อย 30-45 นาทีหลังรับประทาน พร้อมดูแลทำความสะอาดช่องปาก (Oral hygiene) ทุกมื้อเพื่อลดแบคทีเรียป้องกัน Aspiration pneumonia", @"all", true),
                    new NicNocActivityItem(@"ป้อนอาหารคำเล็กช้าๆ วางอาหารด้านที่แข็งแรง ตรวจช่องปากไม่ให้มีเศษอาหารค้าง (Oral pocketing) และเตรียมอุปกรณ์ดูดเสมหะพร้อมใช้งานข้างเตียงเสมอ", @"all", true),
                    new NicNocActivityItem(@"ประสานทีมเวชศาสตร์ฟื้นฟู นักแก้ไขการพูด/นักกิจกรรมบำบัด (ST/OT) เพื่อฝึกกล้ามเนื้อการกลืน (Oral motor exercises) และสอนญาติ/ผู้ดูแลเรื่องการเตรียมอาหารดัดแปลงและสัญญาณเตือนการสำลัก", @"afternoon", true),
                    new NicNocActivityItem(@"จัดท่านอนศีรษะสูง ≥ 30 องศาตลอดคืน เฝ้าระวังภาวะสำลักเงียบ (Silent aspiration) เช่น ไข้ต่ำๆ หายใจเร็ว ไอตอนกลางคืน SpO2 ลดลง หรือเสียงปอดมี Crepitation", @"night", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): ผู้ป่วยรับประทานอาหารดัดแปลงตามระดับ IDDSI ด้วยท่า Chin tuck ได้อย่างปลอดภัย ไม่ไอ ไม่สำลัก ไม่มีเสียงพร่าเปียกหลังกลืน ช่องปากสะอาด SpO2 97-99% ฟังปอดชัดเจนทั้งสองข้าง"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00009",
                @"ภาวะระบบประสาทอัตโนมัติทำงานผิดปกติและการฟื้นฟูผู้ป่วยบาดเจ็บไขสันหลัง (Autonomic Dysreflexia & SCI Rehabilitation)",
                @"9. Coping/Stress Tolerance (การเผชิญความเครียด)",
                @"เวชศาสตร์ฟื้นฟู",
                @"การบาดเจ็บไขสันหลังระดับ T6 ขึ้นไป (Spinal Cord Injury ≥ T6) ร่วมกับสิ่งกระตุ้นใต้ระดับพยาธิสภาพ เช่น กระเพาะปัสสาวะเต็ม ท้องผูก สายสวนหักพับ หรือแผลกดทับ",
                @"ผู้ป่วยบ่นปวดศีรษะตุบๆ รุนแรงเฉียบพลัน หน้าแดง คัดจมูก เหงื่อออกมากบริเวณใบหน้าและลำตัวส่วนบน รู้สึกใจสั่นหรือกระสับกระส่าย",
                @"ผู้ป่วยบาดเจ็บไขสันหลัง (SCI) พบความดันโลหิตพุ่งสูงเฉียบพลัน (SBP เพิ่มขึ้น > 20-40 mmHg จากค่าพื้นฐาน) ร่วมกับชีพจรช้า (Reflex bradycardia), ผิวหนังเหนือระดับบาดเจ็บแดงร้อนเหงื่อออก แต่ใต้ระดับบาดเจ็บเย็นซีด",
                @"ความสมดุลระบบประสาทอัตโนมัติและการฟื้นฟูการเคลื่อนไหว (Neurological Status: NOC 0909 / Mobility: NOC 0208) - ความดันโลหิตกลับสู่ระดับปกติภายใน 15-30 นาที ไม่มีภาวะแทรกซ้อนจากความดันสูง (Stroke/Seizure), ระบบขับถ่ายและผิวหนังปลอดภัย สามารถฝึกย้ายตัวและฟื้นฟูสภาพได้ตามแผน",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"เฝ้าระวังสัญญาณเตือน Autonomic Dysreflexia (ความดันโลหิตพุ่งสูง ปวดศีรษะตุบๆ หน้าแดง เหงื่อออก) หากเกิดอาการให้รีบจัดท่านั่งตัวตรง 90 องศา คลายเสื้อผ้า/เข็มขัดที่รัดแน่น ตรวจหาและแก้ไขสิ่งกระตุ้นทันที (ตรวจสายสวนปัสสาวะหักพับ/กระเพาะปัสสาวะเต็ม/อุจจาระอัดแน่น) และวัด BP ทุก 2-5 นาที", @"all", true),
                    new NicNocActivityItem(@"ดูแลโปรแกรมขับถ่ายปัสสาวะเป็นเวลา (Clean Intermittent Catheterization: CIC ทุก 4-6 ชม. ไม่ให้ Bladder > 400-500 mL) และโปรแกรมขับถ่ายอุจจาระสม่ำเสมอ (Scheduled Bowel Program) เพื่อป้องกันสิ่งกระตุ้น AD", @"all", true),
                    new NicNocActivityItem(@"ฝึกการย้ายตัวขึ้นรถเข็นอย่างปลอดภัย (Wheelchair transfer) ฝึกยกก้นลดแรงกดทุก 15-30 นาที (Pressure-relief push-ups) และฝึกการไอแบบช่วยกดหน้าท้อง (Assisted / Quad cough) เพื่อขับเสมหะ", @"morning", true),
                    new NicNocActivityItem(@"ทำกายภาพบำบัดขยับข้อต่อ (ROM exercise) ป้องกันข้อติดแข็ง สวมอุปกรณ์พยุงข้อเท้า/มือ (Splint) ตามแผนการฟื้นฟู และประสานทีมเวชศาสตร์ฟื้นฟู PT/OT", @"afternoon", true),
                    new NicNocActivityItem(@"พลิกตะแคงตัวทุก 2 ชั่วโมงตลอดคืน ตรวจประเมินผิวหนังบริเวณปุ่มกระดูก (ก้นกบ ส้นเท้า สะโพก) ไม่ให้เกิดรอยแดงหรือแผลกดทับ และเฝ้าระวังความดันโลหิต/อาการปวดศีรษะ", @"night", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): สัญญาณชีพคงที่ BP อยู่ในเกณฑ์ปกติ ไม่มีอาการปวดศีรษะหรือเหงื่อออกผิดปกติ กระเพาะปัสสาวะและลำไส้ระบายได้ดีตามตาราง ผิวหนังบริเวณปุ่มกระดูกปกติไม่เกิดแผลกดทับ ผู้ป่วยร่วมมือฝึกย้ายตัวและกายภาพบำบัดได้ดี"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00108",
                @"พร่องความสามารถในการดูแลตนเองและภาวะถดถอยของร่างกาย (Self-Care Deficit & Cardiopulmonary/Deconditioning Rehab)",
                @"4. Activity/Rest (กิจกรรมและการพักผ่อน)",
                @"เวชศาสตร์ฟื้นฟู",
                @"ภาวะถดถอยของสมรรถภาพร่างกายจากการนอนโรงพยาบาลนาน (Hospital-associated deconditioning), ความทนทานต่อกิจกรรมลดลงจากโรคหัวใจและปอด, กล้ามเนื้ออ่อนแรง",
                @"ผู้ป่วยบอกว่าเหนื่อยง่าย อ่อนเพลีย ลุกเดินหรือทำกิจวัตรประจำวันเองไม่ไหว กลัวหน้ามืดหรือหกล้มเมื่อต้องลุกจากเตียง",
                @"คะแนน Barthel ADL Index ลดลง ต้องการความช่วยเหลือในการอาบน้ำ แต่งตัว ลุกยืน/เดิน, ขณะออกแรง HR เพิ่มขึ้นเร็ว SpO2 ลดลง หรือ Borg RPE > 4/10, มีภาวะกล้ามเนื้อลีบอ่อนแรงจากการนอนติดเตียง",
                @"ความสามารถในการทำกิจวัตรประจำวันและความทนทานต่อกิจกรรม (Self-Care: ADL NOC 0300 / Activity Tolerance NOC 0005) - ผู้ป่วยสามารถทำกิจวัตรประจำวันและฝึกเดินตามขั้นบันไดกิจกรรมได้เพิ่มขึ้นอย่างปลอดภัย โดย HR/BP/SpO2 อยู่ในเกณฑ์ปลอดภัย (SpO2 ≥ 92%, Borg RPE ≤ 3-4) และไม่เกิดอุบัติเหตุพลัดตกหกล้ม",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"วางแผนและฝึกกิจกรรมบำบัด/เดินฟื้นฟูแบบค่อยเป็นค่อยไป (Graded ADL & Ambulation) ประเมินระดับความเหนื่อยด้วย Borg RPE scale ร่วมกับวัด HR, BP และ SpO2 ก่อน-ระหว่าง-หลังกิจกรรม ร่วมกับทีม PT/OT", @"morning", true),
                    new NicNocActivityItem(@"สอนเทคนิคสงวนพลังงาน (Energy conservation techniques) การจัดลำดับงานสลับพัก การใช้อุปกรณ์ช่วยเดิน/อุปกรณ์ช่วยทำกิจวัตร (Walker/Adaptive aids) และฝึกการหายใจแบบห่อปาก/ใช้กะบังลม (Pursed-lip & Diaphragmatic breathing)", @"afternoon", true),
                    new NicNocActivityItem(@"จัดสิ่งแวดล้อมปลอดภัยป้องกันพลัดตกหกล้ม สวมรองเท้ากันลื่น ตรวจประเมินภาวะความดันโลหิตตกเมื่อเปลี่ยนท่า (Orthostatic hypotension) ก่อนลุกยืนทุกครั้ง", @"all", true),
                    new NicNocActivityItem(@"ส่งเสริมการนอนหลับพักผ่อนอย่างเพียงพอในช่วงกลางคืน ลดสิ่งรบกวน และประเมินระดับความอ่อนล้าเพื่อปรับความหนักของโปรแกรมฟื้นฟูในวันถัดไป", @"night", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): ผู้ป่วยสามารถลุกนั่ง เดินฝึกสมรรถภาพ และมีส่วนร่วมในการทำกิจวัตรประจำวันได้เพิ่มขึ้น สัญญาณชีพและ SpO2 คงที่ตลอดการฝึก Borg RPE อยู่ในระดับ 2-3 ไม่หอบเหนื่อย ไม่มีอาการหน้ามืดหรือหกล้ม"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00040",
                @"เสี่ยงต่อกลุ่มอาการจากการไม่ใช้งาน กล้ามเนื้อเกร็งและข้อติดแข็ง (Risk for Disuse Syndrome: Spasticity & Contracture Prevention)",
                @"4. Activity/Rest (กิจกรรมและการพักผ่อน)",
                @"เวชศาสตร์ฟื้นฟู",
                @"การเคลื่อนไหวร่างกายลดลงเป็นเวลานาน ภาวะกล้ามเนื้อหดเกร็ง (Spasticity) จากรอยโรคระบบประสาทส่วนกลาง (Stroke/SCI/TBI) หรือการถูกจำกัดการเคลื่อนไหว",
                @"ผู้ป่วยและญาติบอกว่าแขนขาข้างที่อ่อนแรงมีอาการเกร็งแข็ง เหยียดออกยาก รู้สึกตึงปวดเวลาขยับข้อต่อ",
                @"ตรวจพบความตึงตัวกล้ามเนื้อเพิ่มขึ้น Modified Ashworth Scale (MAS) Grade 1+ ถึง 3, พิสัยการเคลื่อนไหวข้อ (ROM) เริ่มลดลงที่ข้อมือ ข้อศอก หรือข้อเท้า เสี่ยงข้อติดแข็ง (Contracture) และผิวหนังเสียดสีใต้เฝือกพยุง",
                @"การป้องกันภาวะแทรกซ้อนจากการไม่ใช้งานและการคงพิสัยข้อต่อ (Immobility Consequences: NOC 0204 / Joint Movement: NOC 0206) - ระดับการเกร็งกล้ามเนื้อ (MAS) ควบคุมได้ พิสัยการเคลื่อนไหวข้อต่อคงเดิมหรือไม่ลดลง ไม่เกิดข้อติดแข็ง (Contracture) และไม่มีแผลกดทับจากการใส่อุปกรณ์พยุง",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"ประเมินระดับความเกร็งของกล้ามเนื้อด้วย Modified Ashworth Scale (MAS) ทำการยืดเหยียดกล้ามเนื้ออย่างช้าๆ ค้างไว้ 20-30 วินาที (Slow sustained stretching) และตรวจผิวหนังทุกครั้งที่ใส่-ถอดอุปกรณ์พยุงข้อ (AFO / Resting hand splint)", @"all", true),
                    new NicNocActivityItem(@"ทำ Passive / Active-assistive ROM exercise ทุกข้อต่ออย่างนุ่มนวลวันละ 2-3 รอบ และประสานการให้ยาลดอาการเกร็ง (เช่น Baclofen/Tizanidine) ให้ตรงช่วงเวลาก่อนทำกายภาพบำบัดเพื่อผลลัพธ์สูงสุด", @"morning", true),
                    new NicNocActivityItem(@"จัดท่าทางเพื่อการฟื้นฟู (Functional / Anti-spasticity positioning) จัดท่านอนคว่ำหรือเหยียดสะโพก-เข่าตามข้อบ่งชี้ และกระตุ้นการลงน้ำหนักที่ข้อต่อตามแผนนักกายภาพบำบัด", @"afternoon", true),
                    new NicNocActivityItem(@"จัดท่าหนุนลดแรงกดบริเวณส้นเท้า ข้อศอก และตาตุ่ม (Heel/elbow offloading) ใส่ Resting splint ให้ได้แนวถูกต้องตลอดคืน และตรวจสีผิว/การไหลเวียนปลายมือปลายเท้า", @"night", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): อาการกล้ามเนื้อเกร็งลดลง พิสัยการเคลื่อนไหวข้อต่อ (ROM) คงสภาพดีไม่เกิดข้อติดแข็ง สามารถสวมใส่ AFO/Resting splint ได้ถูกต้อง ผิวหนังใต้เฝือกพยุงปกติไม่แดงหรือพอง"
            ));
            // === หมวด "การล้างไตและโรคไต" (4 แผนการพยาบาล) ===
            list.Add(new NicNocDiagnosisItem(
                @"00204",
                @"การไหลเวียนเลือดส่วนปลายไม่มีประสิทธิภาพและการดูแลเส้นฟอกเลือด (Ineffective Peripheral Tissue Perfusion: Dialysis Vascular Access AVF/AVG/DLC)",
                @"4. Activity/Rest (กิจกรรมและการพักผ่อน)",
                @"การล้างไตและโรคไต",
                @"การมีเส้นเลือดสำหรับฟอกเลือด (AVF/AVG) หรือสายสวนหลอดเลือดล้างไต (DLC/Permcath) เสี่ยงต่อการอุดตันจากลิ่มเลือด (Thrombosis), การตีบแคบ, เลือดออกหลังฟอกเลือด, ภาวะขาดเลือดปลายมือ (Steal syndrome) และการติดเชื้อ",
                @"ผู้ป่วยบอกว่ากังวลเรื่องเส้นฟอกเลือดจะตัน หรือบ่นปวดชาเย็นปลายนิ้วมือข้างที่มีเส้นฟอกเลือด / เจ็บบริเวณสายสวนฟอกเลือด",
                @"แขนข้างที่มี AVF/AVG มีรอยเจาะหลังฟอกเลือด ต้องคลำ Thrill และฟัง Bruit ทุกเวร, หรือมีสาย DLC/Permcath ที่คอ/หน้าอก ต้องดูแลแผลปลอดเชื้อและเฝ้าระวังเลือดซึม/บวมแดง",
                @"การไหลเวียนเลือดส่วนปลายและสภาพเส้นฟอกเลือดสมบูรณ์ (Tissue Perfusion: Peripheral NOC 0407 / Infection Severity NOC 0703) - AVF/AVG คลำ Thrill และฟังเสียง Bruit ได้ชัดเจนสม่ำเสมอ ปลายมืออุ่นดีไม่ชาเขียว (ไม่มี Steal syndrome), ไม่มีเลือดออกหรือ Hematoma และแผลสายสวน DLC/Permcath แห้งสะอาดไม่ติดเชื้อ",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"คลำการสั่นสะเทือน (Thrill) และฟังเสียงฟู่ (Bruit) ของเส้นฟอกเลือด AVF/AVG ทุกเวร ติดป้ายห้ามวัดความดัน เจาะเลือด หรือเปิดเส้น IV แขนข้างที่มีเส้นฟอกเลือดอย่างเคร่งครัด (No BP / No IV / No Venipuncture)", @"all", true),
                    new NicNocActivityItem(@"ประเมินภาวะ Steal syndrome (มือเย็น ซีด ชา ปวดปลายนิ้ว Capillary refill > 3 วินาที) ตรวจสังเกตเลือดออก ก้อนเลือด (Hematoma) หรือโป่งพอง (Aneurysm) และตรวจความเรียบร้อยของแผลสายสวน DLC/Permcath ป้องกันการติดเชื้อ CLABSI", @"all", true),
                    new NicNocActivityItem(@"ตรวจสอบสภาพเส้นฟอกเลือดก่อนส่งไปห้องไตเทียม (Pre-HD access check) ตรวจความพร้อมผลเลือดก่อนฟอก (BUN/Cr/Electrolytes/CBC) และหลีกเลี่ยงการกดรัดแขน", @"morning", true),
                    new NicNocActivityItem(@"หลังกลับจากฟอกเลือด สังเกตจุดกดห้ามเลือดไม่ให้แน่นจนกดปิด Thrill ปลดสายรัดห้ามเลือดตามเวลาที่กำหนด ตรวจเช็กเลือดซึมและคลำ Thrill ซ้ำหลังคลายผ้าก๊อซ", @"afternoon", true),
                    new NicNocActivityItem(@"จัดท่าแขนข้างที่มีเส้นฟอกเลือดให้วางพักสบายไม่ถูกนอนทับหรือพับงอเป็นเวลานาน และเฝ้าระวังเลือดออกซ้ำ (Delayed oozing) ในช่วงกลางคืน", @"night", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): เส้นฟอกเลือด AVF/AVG คลำ Thrill และฟัง Bruit ได้ชัดเจนดีทั้งเวร ปลายมืออุ่นสีชมพูไม่ชา ไม่มีเลือดออกหรือ Hematoma แผลสายสวน DLC/Permcath แห้งสะอาดไม่มีบวมแดงและไม่พบการติดเชื้อ"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00200",
                @"เสี่ยงต่อความดันโลหิตต่ำและภาวะแทรกซ้อนจากการฟอกเลือด (Risk for Decreased Cardiac Tissue Perfusion: IDH & Dialysis Disequilibrium Syndrome)",
                @"4. Activity/Rest (กิจกรรมและการพักผ่อน)",
                @"การล้างไตและโรคไต",
                @"การดึงน้ำออกรวดเร็วระหว่างฟอกเลือด (Ultrafiltration rate สูง), น้ำหนักตัวที่เพิ่มขึ้นระหว่างรอบฟอก (IDWG) สูง, การรับประทานยาลดความดันก่อนฟอก และการลดลงของยูเรียในเลือดอย่างรวดเร็ว (Dialysis Disequilibrium Syndrome: DDS)",
                @"ผู้ป่วยบ่นวิงเวียน หน้ามืด คลื่นไส้ เป็นตะคริวที่น่อง หรือบ่นปวดศีรษะ ตาพร่า กระสับกระส่ายหลังกลับจากฟอกเลือด",
                @"ผู้ป่วยเพิ่งเสร็จสิ้นการฟอกเลือดด้วยเครื่องไตเทียม (Post-HD) หรือเตรียมส่งฟอกเลือด, มีโอกาสเกิดความดันโลหิตตก (IDH: SBP ลดลง ≥ 20 mmHg หรือ SBP < 90 mmHg), ตะคริวกล้ามเนื้อ หรืออาการทางระบบประสาทจาก DDS (ปวดศีรษะ อาเจียน สับสน ซึม ชัก)",
                @"การไหลเวียนโลหิตและสมดุลสารน้ำคงที่หลังฟอกเลือด (Circulation Status: NOC 0401 / Fluid Balance: NOC 0601) - สัญญาณชีพคงที่หลังฟอกเลือด (BP ≥ 100/60 mmHg) ไม่มีอาการหน้ามืด ตะคริว หรือความดันตกขณะเปลี่ยนท่า, ระดับความรู้สึกตัวดี GCS 15 ไม่มีอาการของภาวะ DDS",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"ชั่งน้ำหนักก่อนฟอกเลือดเปรียบเทียบกับ Dry weight (ประเมิน IDWG) และตรวจสอบคำสั่งแพทย์เรื่องการงดยาลดความดันโลหิตก่อนฟอกเลือด (Hold antihypertensive medications pre-HD)", @"morning", true),
                    new NicNocActivityItem(@"ติดตามสัญญาณชีพหลังกลับจากฟอกเลือดทุก 15-30 นาทีในช่วง 1-2 ชั่วโมงแรก คัดกรองภาวะความดันตก (IDH) อาการหน้ามืด เหงื่อออก ตะคริว และเฝ้าระวังอาการทางระบบประสาทของภาวะ DDS (ปวดศีรษะ คลื่นไส้อาเจียน สับสน กระสับกระส่าย ชัก)", @"all", true),
                    new NicNocActivityItem(@"ประเมินภาวะความดันตกเมื่อเปลี่ยนท่า (Orthostatic BP) ก่อนอนุญาตให้ผู้ป่วยลุกเดินหลังฟอกเลือด หาก BP ตกให้รีบจัดท่านอนราบยกปลายเท้าสูง (Trendelenburg/Leg raise) ดูแลให้ 0.9% NSS bolus และรายงานแพทย์ทันที", @"afternoon", true),
                    new NicNocActivityItem(@"เฝ้าระวังเลือดออกช้าจากเส้นฟอกเลือด ติดตามสัญญาณชีพ อาการทางระบบประสาท (GCS/Neuro signs) และบันทึก I/O ตลอดคืน", @"night", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): หลังฟอกเลือดผู้ป่วยสัญญาณชีพคงที่ BP อยู่ในเกณฑ์ปกติ ไม่มีอาการหน้ามืด ตะคริว หรือ Orthostatic hypotension รู้สึกตัวดี GCS 15 ไม่ปวดศีรษะ ไม่คลื่นไส้อาเจียน ไม่พบภาวะ DDS"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00266",
                @"เสี่ยงต่อการติดเชื้อในช่องท้องและแผลสายล้างไตทางช่องท้อง (Risk for Catheter/Peritoneal Site Infection: CAPD/APD & Peritonitis)",
                @"11. Safety/Protection (ความปลอดภัย)",
                @"การล้างไตและโรคไต",
                @"การมีสายล้างไตทางช่องท้อง (Tenckhoff catheter) คาอยู่เป็นทางเข้าของเชื้อโรค การปนเปื้อนระหว่างเปลี่ยนถ่ายน้ำยาล้างไต (Touch contamination) หรือการอักเสบติดเชื้อบริเวณรูเปิดสาย (Exit-site / Tunnel infection)",
                @"ผู้ป่วยบ่นปวดท้อง แน่นท้อง รู้สึกมีไข้ หนาวสั่น คลื่นไส้ หรือบ่นเจ็บแดงมีหนองซึมรอบรูเปิดสายล้างไตทางช่องท้อง",
                @"ผู้ป่วยล้างไตทางช่องท้อง (CAPD/APD) ต้องประเมินความใสของน้ำยากำไรที่ปล่อยออก (Effluent clarity) ทุกครั้ง หากน้ำยาขุ่น มีไฟบริน (Fibrin) ปวดท้องกดเจ็บ (Rebound tenderness) หรือ Exit-site บวมแดงมีหนอง บ่งชี้ภาวะติดเชื้อในช่องท้อง (PD Peritonitis)",
                @"การป้องกันและควบคุมการติดเชื้อในช่องท้องและแผลสายล้างไต (Infection Severity: NOC 0703 / Tissue Integrity: NOC 1101) - น้ำยาล้างไตที่ปล่อยออกใสปกติไม่มีตะกอนหรือไฟบริน ไม่มีอาการปวดท้องหรือไข้, แผลรูเปิดสายล้างไต (Exit-site) แห้งสะอาดไม่มีบวมแดงหนอง และได้สมดุลกำไรน้ำ (UF) ตามเป้าหมาย",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"ปฏิบัติตามหลักปราศจากเชื้ออย่างเคร่งครัด (Strict aseptic technique) สวมหน้ากาก ล้างมือ 6 ขั้นตอนขณะเปลี่ยนถ่ายน้ำยา CAPD ตรวจสอบความใส/ขุ่นของน้ำยาที่ปล่อยออก (Effluent clarity), ตะกอนไฟบริน และบันทึกสมดุลกำไรน้ำ (UF balance) ทุกรอบ", @"all", true),
                    new NicNocActivityItem(@"คัดกรองภาวะเยื่อบุช่องท้องอักเสบ (Peritonitis: น้ำยาขุ่น ปวดท้อง ไข้ คลื่นไส้) หากสงสัยให้รีบเก็บน้ำยาส่งตรวจ Cell count/Differential, Gram stain และ Culture ทันที พร้อมบริหารยาปฏิชีวนะเข้าทางช่องท้อง (IP Antibiotics) ตามแผนการรักษา", @"all", true),
                    new NicNocActivityItem(@"ทำแผลรูเปิดสายล้างไตทางช่องท้อง (Sterile exit-site care) ด้วย 0.9% NSS หรือน้ำยาฆ่าเชื้อตามมาตรฐาน ทาครีมยาปฏิชีวนะป้องกันการติดเชื้อ (Mupirocin/Gentamicin cream) และยึดตรึงสาย (Catheter immobilization) ไม่ให้ดึงรั้ง", @"morning", true),
                    new NicNocActivityItem(@"ประเมินและทบทวนขั้นตอนการเปลี่ยนถ่ายน้ำยาและการดูแลแผลแบบสาธิตย้อนกลับ (Teach-back) กับผู้ป่วยและผู้ดูแลเพื่อป้องกันการปนเปื้อนเมื่อกลับบ้าน", @"afternoon", true),
                    new NicNocActivityItem(@"ตรวจสอบข้อต่อ Transfer set และสายเครื่องล้างไตอัตโนมัติ (APD cycler) ไม่ให้หักพับ รั่วซึม หรือเกิดสัญญาณเตือนการระบายน้ำยาขัดข้องตลอดคืน", @"night", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): เปลี่ยนถ่ายน้ำยา CAPD/APD ได้เรียบร้อยตามหลักปลอดเชื้อ น้ำยาที่ปล่อยออกสีเหลืองใสไม่ขุ่น ไม่มีไฟบริน ได้กำไรน้ำ (UF) ตามเกณฑ์ ไม่มีไข้ ไม่ปวดท้อง แผล Exit-site แห้งสะอาดไม่บวมแดง"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00025",
                @"เสี่ยงต่อความไม่สมดุลของสารน้ำ เกลือแร่ และภาวะของเสียคั่ง (Risk for Imbalanced Fluid Volume: Uremic Complications & Hyperkalemia)",
                @"2. Nutrition (ภาวะโภชนาการและสารน้ำ)",
                @"การล้างไตและโรคไต",
                @"การทำงานของไตลดลงอย่างรุนแรง (ESRD/AKI) ไม่สามารถขับน้ำ โพแทสเซียม ฟอสเฟต กรด และของเสียยูเรียออกจากร่างกายได้ตามปกติ เสี่ยงน้ำท่วมปอด หัวใจเต้นผิดจังหวะจากโพแทสเซียมสูง และภาวะยูรีเมีย (Uremia)",
                @"ผู้ป่วยบ่นอ่อนเพลีย เบื่ออาหาร คลื่นไส้ คันตามผิวหนัง นอนราบไม่ได้ หรือรู้สึกใจสั่น แขนขาอ่อนแรง",
                @"ผลเลือดพบ BUN/Cr สูง, Serum K+ > 5.5 mEq/L, HCO3- ต่ำ (Metabolic acidosis), ฟอสเฟตสูง, มีอาการบวมกดบุ๋ม (Pitting edema), ฟังปอดมีเสียง Crepitation หรือพบสัญญาณ Uremic encephalopathy (ซึม สับสน Asterixis) / เลือดออกง่าย",
                @"ความสมดุลของสารน้ำ เกลือแร่ และความปลอดภัยจากภาวะยูรีเมีย (Fluid Balance: NOC 0601 / Electrolyte & Acid/Base Balance: NOC 0606) - ระดับโพแทสเซียม (K+ 3.5-5.0 mEq/L) และเกลือแร่อยู่ในเกณฑ์ปลอดภัย คลื่นไฟฟ้าหัวใจปกติ ไม่มีน้ำท่วมปอด (SpO2 ≥ 95%) และไม่เกิดภาวะแทรกซ้อนรุนแรงจากยูรีเมีย (Uremic encephalopathy/pericarditis/bleeding)",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"ชั่งน้ำหนักตัวทุกเช้าเวลาเดียวกัน ติดตามผลเลือด BUN, Cr, K+, Na+, HCO3-, Ca2+, PO4 และดูแลอาหารโรคไตจำกัดโซเดียม โพแทสเซียม และฟอสเฟต (Renal low-K/Na/PO4 diet)", @"morning", true),
                    new NicNocActivityItem(@"บันทึก Strict I/O และจำกัดปริมาณน้ำดื่มตามแผนการรักษา เฝ้าระวังภาวะแทรกซ้อนจากของเสียคั่ง (Uremic encephalopathy: ซึม สับสน มือสั่น Asterixis, เยื่อหุ้มหัวใจอักเสบ Pericardial friction rub, เลือดออกง่าย) และติดตาม EKG คัดกรอง Hyperkalemia (Peaked T wave, Widened QRS)", @"all", true),
                    new NicNocActivityItem(@"บริหารยาจับฟอสเฟตพร้อมอาหาร (Phosphate binders), ยาขับโพแทสเซียม (Kalimate/SPS) หรือยาฉุกเฉินลดโพแทสเซียม (10% Calcium gluconate, RI + 50% Glucose) และเตรียมความพร้อมส่งฟอกเลือดฉุกเฉินหากมีข้อบ่งชี้ AEIOU", @"afternoon", true),
                    new NicNocActivityItem(@"จัดท่านอนศีรษะสูงเฝ้าระวังอาการหอบเหนื่อยตอนกลางคืน (Orthopnea/PND), ติดตาม SpO2 และดูแลผิวหนังชุ่มชื้นบรรเทาอาการคันจากของเสียคั่ง (Uremic pruritus)", @"night", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): สมดุลน้ำและเกลือแร่ดีขึ้น ค่า K+ ลดลงสู่เกณฑ์ปลอดภัย คลื่นไฟฟ้าหัวใจปกติ หายใจสะดวกไม่มีอาการหอบเหนื่อยหรือน้ำท่วมปอด รู้สึกตัวดีไม่ซึมสับสน ไม่มีเลือดออกผิดปกติ"
            ));
            // === หมวด "วิกฤตและอายุรกรรม" (4 แผนการพยาบาล) ===
            list.Add(new NicNocDiagnosisItem(
                @"00030",
                @"การแลกเปลี่ยนก๊าซบกพร่องจากลิ่มเลือดอุดกั้นในปอด / ภาวะหายใจล้มเหลว (Impaired Gas Exchange: Acute PE / Respiratory Failure)",
                @"3. Elimination and Exchange (การขับถ่ายและการแลกเปลี่ยน)",
                @"วิกฤตและอายุรกรรม",
                @"การอุดกั้นหลอดเลือดแดงปอดจากลิ่มเลือด (Acute Pulmonary Embolism) ทำให้เกิดความไม่สมดุลระหว่างการระบายอากาศและการไหลเวียนเลือด (V/Q mismatch), ภาวะหัวใจห้องล่างขวาทำงานหนัก (RV strain) และเนื้อปอดแลกเปลี่ยนออกซิเจนลดลง",
                @"ผู้ป่วยบ่นหายใจเหนื่อยหอบเฉียบพลัน เจ็บหน้าอกแปลบเวลาหายใจเข้าลึกๆ (Pleuritic chest pain) ใจสั่น รู้สึกหวิวคล้ายจะเป็นลม",
                @"หายใจเร็ว RR > 24-30/min, SpO2 < 92-94% on room air, ชีพจรเต้นเร็ว Tachycardia HR > 100-110/min, ผล CTA chest พบลิ่มเลือดอุดกั้นในปอด (PE) หรือ ABG พบ Hypoxemia, ได้รับยาต้านการแข็งตัวของเลือด (Anticoagulant: Heparin/LMWH/DOAC)",
                @"ประสิทธิภาพการแลกเปลี่ยนก๊าซและความปลอดภัยจากการรักษาด้วยยาต้านการแข็งตัวของเลือด (Respiratory Status: Gas Exchange NOC 0402) - SpO2 ≥ 94-95%, RR 16-22/min, อาการหอบเหนื่อยและเจ็บหน้าอกลดลง สัญญาณชีพคงที่ และไม่เกิดภาวะเลือดออกรุนแรง (Major bleeding) จากยาต้านการแข็งตัวของเลือด",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"ติดตามสัญญาณชีพ SpO2 อัตราและลักษณะการหายใจอย่างต่อเนื่อง ดูแลให้ Oxygen therapy ตามแผนการรักษาเพื่อคง SpO2 ≥ 94% จัดท่านอนศีรษะสูง 45 องศา (Semi-Fowler's) และเฝ้าระวังภาวะเลือดออก (Bleeding precautions: จ้ำเลือด ปัสสาวะเป็นเลือด ถ่ายดำ เลือดออกในสมอง) จากยา Anticoagulant/Thrombolytic", @"all", true),
                    new NicNocActivityItem(@"ติดตามผลตรวจ ABG, D-dimer, aPTT/INR (ปรับยา Heparin/Warfarin ตามเป้าหมาย), Troponin/BNP และคลื่นไฟฟ้าหัวใจประเมินภาวะหัวใจห้องล่างขวาทำงานหนัก (RV strain)", @"morning", true),
                    new NicNocActivityItem(@"จำกัดกิจกรรมบนเตียงในช่วงวิกฤตและค่อยๆ เพิ่มกิจกรรมตามความคงที่ของระบบไหลเวียนโลหิต (Hemodynamic stability) พร้อมแนะนำการป้องกันภาวะ DVT ซ้ำ", @"afternoon", true),
                    new NicNocActivityItem(@"เฝ้าระวังอาการทรุดลงเฉียบพลันตลอดคืน เช่น SpO2 ลดต่ำลง หัวใจเต้นเร็วผิดปกติ ความดันตก เจ็บหน้าอกรุนแรง หรือไอเป็นเลือด (Hemoptysis) และเตรียมอุปกรณ์ช่วยหายใจพร้อมใช้", @"night", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): การแลกเปลี่ยนก๊าซดีขึ้น SpO2 96-98% หายใจสะดวกขึ้น RR 18-20/min อาการเจ็บหน้าอกลดลง สัญญาณชีพคงที่ ผล aPTT/INR อยู่ในช่วงเป้าหมาย และไม่พบภาวะเลือดออกผิดปกติ"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00029",
                @"ปริมาณเลือดที่สูบฉีดออกจากหัวใจลดลงและหัวใจเต้นผิดจังหวะ (Decreased Cardiac Output: Atrial Fibrillation / Arrhythmia)",
                @"4. Activity/Rest (กิจกรรมและการพักผ่อน)",
                @"วิกฤตและอายุรกรรม",
                @"การนำไฟฟ้าหัวใจผิดปกติ (Atrial Fibrillation with RVR / Supraventricular or Ventricular Arrhythmia) ทำให้หัวใจห้องบนบีบตัวไม่มีประสิทธิภาพ อัตราการเต้นหัวใจเร็วหรือไม่สม่ำเสมอ และเสี่ยงเกิดลิ่มเลือดอุดตันสมอง",
                @"ผู้ป่วยบ่นใจสั่น หวิวๆ แน่นหน้าอก เหนื่อยง่ายเวลาออกแรง หรือมีอาการหน้ามืดวิงเวียนศีรษะ",
                @"Monitor EKG พบจังหวะหัวใจเต้นผิดจังหวะ (AF / Irregularly irregular rhythm) HR > 110-130/min, คลำชีพจรไม่สม่ำเสมอพบ Pulse deficit (Apical > Radial), ความดันโลหิตอาจต่ำลง ปลายมือปลายเท้าเย็น หรือปัสสาวะออกลดลง",
                @"ประสิทธิภาพการสูบฉีดเลือดของหัวใจและการควบคุมจังหวะหัวใจ (Cardiac Pump Effectiveness: NOC 0400) - อัตราการเต้นหัวใจควบคุมได้ในเกณฑ์เป้าหมาย (HR 60-100/min หรือกลับสู่ Sinus rhythm), สัญญาณชีพคงที่ ไม่มีอาการเจ็บหน้าอก หน้ามืด หรือปลายมือเย็น, ปัสสาวะออก ≥ 0.5 mL/kg/hr และไม่เกิดภาวะแทรกซ้อนลิ่มเลือดหรือเลือดออก",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"ติดตามคลื่นไฟฟ้าหัวใจต่อเนื่อง (Continuous EKG monitoring) นับชีพจรยอดหัวใจเทียบชีพจรข้อมือ (Apical-Radial pulse deficit) ประเมินสัญญาณชีพและอวัยวะส่วนปลาย (ระดับความรู้สึกตัว สีผิว ปลายมืออุ่น ปัสสาวะ) บริหารยาควบคุมอัตรา/จังหวะหัวใจ (Beta-blocker/CCBs/Digoxin/Amiodarone) และเฝ้าระวังเลือดออกจากยาต้านการแข็งตัวของเลือด", @"all", true),
                    new NicNocActivityItem(@"ตรวจคลื่นไฟฟ้าหัวใจ 12-Lead EKG ตามแผนการรักษา ติดตามผลเกลือแร่ K+, Mg2+ (รักษาระดับ K+ > 4.0, Mg2+ > 2.0 ป้องกัน Arrhythmia) ค่า INR และการทำงานของต่อมไทรอยด์ (TFT)", @"morning", true),
                    new NicNocActivityItem(@"แนะนำหลีกเลี่ยงสิ่งกระตุ้นหัวใจเต้นเร็ว (กาเฟอีน แอลกอฮอล์ ความเครียด) และประเมินอาการหน้ามืดหรือความดันตกขณะเปลี่ยนท่า (Orthostatic check) หลังได้รับยาควบคุมชีพจร", @"afternoon", true),
                    new NicNocActivityItem(@"เฝ้าระวังอาการใจสั่น หอบเหนื่อย อัตราการเต้นหัวใจพุ่งสูง (RVR) และคัดกรองสัญญาณเตือนโรคหลอดเลือดสมองเฉียบพลัน (FAST / Stroke signs) ตลอดช่วงกลางคืน", @"night", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): อัตราการเต้นหัวใจควบคุมได้ดี HR 72-88/min สัญญาณชีพคงที่ อาการใจสั่นและเหนื่อยลดลง ปลายมืออุ่นดี ปัสสาวะออกปกติ รู้สึกตัวดีไม่มีอาการทางระบบประสาทหรือภาวะเลือดออกผิดปกติ"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00039",
                @"เสี่ยงต่อการสำลักจากการให้อาหารทางสายยาง (Risk for Aspiration: NG Tube / Enteral Feeding Care)",
                @"11. Safety/Protection (ความปลอดภัย)",
                @"วิกฤตและอายุรกรรม",
                @"การได้รับอาหารและยาทางสายยางให้อาหาร (Nasogastric / Orogastric tube) ร่วมกับระดับความรู้สึกตัวลดลง กล้ามเนื้อหูรูดหลอดอาหารหย่อน การเคลื่อนไหวของกระเพาะอาหารช้า หรือตำแหน่งสายยางเลื่อนหลุด",
                @"ผู้ป่วยหรือญาติกังวลเรื่องการสำลักอาหารทางสายยาง หรือผู้ป่วยบ่นแน่นท้อง คลื่นไส้ ระคายเคืองจมูกและลำคอ",
                @"ผู้ป่วยคาสาย NG tube เพื่อรับอาหารทางสาย (BD / Continuous enteral feeding), ต้องตรวจสอบตำแหน่งสาย ความลึกที่ขีดกำหนด และปริมาณอาหารค้างในกระเพาะอาหาร (GRV) ก่อนให้ทุกมื้อเพื่อป้องกันการสำลักลงปอด",
                @"การป้องกันการสำลักและภาวะโภชนาการที่เพียงพอ (Aspiration Prevention: NOC 1918 / Nutritional Status: NOC 1008) - รับอาหารและยาทางสายยางได้ครบตามแผนโดยไม่มีอาการไอ สำลัก อาเจียน หรือท้องอืด, GRV อยู่ในเกณฑ์ปลอดภัย (< 200-250 mL), SpO2 ≥ 95%, สาย NG อยู่ในตำแหน่งถูกต้องและไม่มีแผลกดทับที่รูจมูก",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"ตรวจสอบตำแหน่งและความลึกของสาย NG tube (ขีดเครื่องหมายที่จมูก/ทดสอบเสียงลมหรือ pH) และประเมินปริมาณอาหารค้างในกระเพาะ (Gastric Residual Volume: GRV) ก่อนให้อาหารทุกมื้อ จัดศีรษะสูง 30-45 องศาตลอดเวลาที่ให้และคงไว้อย่างน้อย 30-60 นาทีหลังให้ พร้อมล้างสายด้วยน้ำสะอาด 30-50 mL ก่อนและหลังให้อาหาร/ยา", @"all", true),
                    new NicNocActivityItem(@"ดูแลความสะอาดช่องปากและฟัน (Oral hygiene) ทุกเช้า-เย็น เปลี่ยนพลาสเตอร์ยึดสายและตรวจผิวหนังบริเวณรูจมูกป้องกันแผลกดทับ (Nasal pressure injury) พร้อมฟังเสียงการทำงานของลำไส้ (Bowel sounds) และประเมินภาวะโภชนาการประจำวัน", @"morning", true),
                    new NicNocActivityItem(@"ติดตามภาวะไม่ทนต่ออาหารทางสายยาง (Feeding intolerance: ท้องเสีย ท้องอืด ปวดมวนท้อง คลื่นไส้อาเจียน หรืออาหารไหลย้อน) ปรับอัตราการหยดอาหารให้ช้าลงและรายงานแพทย์หาก GRV สูงซ้ำ", @"afternoon", true),
                    new NicNocActivityItem(@"ตรวจสอบการยึดตรึงสาย NG tube ให้มั่นคงป้องกันผู้ป่วยดึงสาย คงระดับหัวเตียงสูง ≥ 30 องศาตลอดคืน และสังเกตอาการไอ เสมหะปนอาหาร หรือ SpO2 ลดลง", @"night", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): สาย NG tube อยู่ในตำแหน่งและความลึกเดิม ไม่มีแผลกดทับที่จมูก รับอาหารและยาทางสายได้ครบตามแผน GRV < 50 mL ไม่มีอาการไอ สำลัก อาเจียน หรือท้องอืด SpO2 97-99% ฟังปอดปกติ"
            ));
            list.Add(new NicNocDiagnosisItem(
                @"00217",
                @"เสี่ยงต่อปฏิกิริยาแพ้รุนแรง (Risk for Allergic Reaction: Anaphylaxis & Drug/Chemo Hypersensitivity)",
                @"11. Safety/Protection (ความปลอดภัย)",
                @"วิกฤตและอายุรกรรม",
                @"การได้รับยาปฏิชีวนะ ยาเคมีบำบัด สารประกอบเลือด สารทึบแสง หรือสารก่อภูมิแพ้ที่มีโอกาสกระตุ้นปฏิกิริยาภูมิไวเกินเฉียบพลันชนิดรุนแรง (Anaphylaxis) และภาวะภูมิแพ้ซ้ำระยะสอง (Biphasic reaction)",
                @"ผู้ป่วยบ่นคันตามตัว ผื่นลมพิษขึ้นเร็ว แน่นหน้าอก กลืนลำบาก รู้สึกปากบวม ตาบวม หายใจไม่อิ่ม หรือหน้ามืดใจสั่นหลังเริ่มให้ยา",
                @"ตรวจพบผื่นลมพิษทั่วตัว (Urticaria), เปลือกตา/ริมฝีปากบวม (Angioedema), เสียงหายใจหวีด (Wheezing / Stridor), SpO2 ลดลง, ความดันโลหิตตกเฉียบพลัน (Anaphylactic shock) หรือปวดแสบแดงบริเวณเส้นเลือดที่ให้ยาเคมีบำบัด",
                @"การควบคุมและป้องกันปฏิกิริยาแพ้รุนแรงทั่วร่างกาย (Allergic Response: Systemic NOC 0705) - ไม่มีภาวะทางเดินหายใจอุดกั้น (Airway patent, SpO2 ≥ 95%), สัญญาณชีพคงที่ BP อยู่ในเกณฑ์ปกติ ผื่นลมพิษและอาการบวมยุบลง ไม่เกิดภาวะ Biphasic anaphylaxis ซ้ำภายใน 4-12 ชั่วโมง และไม่เกิดการรั่วซึมของยาเคมีบำบัด",
                new List<NicNocActivityItem> {
                    new NicNocActivityItem(@"ตรวจสอบประวัติแพ้ยาและสายรัดข้อมือแพ้ยาอย่างเคร่งครัดก่อนบริหารยาทุกชนิด เฝ้าระวังสัญญาณแพ้รุนแรง (ผื่นลมพิษ ตาบวม/ปากบวม เสียง Stridor/Wheezing แน่นหน้าอก BP ตก) หากเกิดอาการให้หยุดยาต้นเหตุทันที เรียกทีมแพทย์ ให้ 0.1% Adrenaline IM หน้าขา ให้ออกซิเจนสูง และเปิดเส้นให้สารน้ำ 0.9% NSS ตามแนวทาง Anaphylaxis", @"all", true),
                    new NicNocActivityItem(@"บริหารยาป้องกันการแพ้ล่วงหน้า (Pre-medication: Antihistamine / Corticosteroid) ตรงเวลาตามแผนการรักษา และตรวจประเมินตำแหน่งเส้นเลือด IV site อย่างใกล้ชิดขณะให้ยาเคมีบำบัดเพื่อป้องกันการรั่วซึม (Extravasation)", @"morning", true),
                    new NicNocActivityItem(@"เฝ้าสังเกตอาการต่อเนื่องอย่างน้อย 4-12 ชั่วโมงหลังอาการสงบ เพื่อคัดกรองปฏิกิริยาแพ้ซ้ำระยะที่สอง (Biphasic anaphylactic reaction) พร้อมติดตาม V/S และ SpO2 เป็นระยะ", @"afternoon", true),
                    new NicNocActivityItem(@"ติดตามการเปิดโล่งของทางเดินหายใจ SpO2 ผื่นผิวหนังตลอดคืน บันทึกประวัติยาที่แพ้ลงเวชระเบียน/ระบบ HIS และติดสายรัดข้อมือแพ้ยาพร้อมให้คำแนะนำผู้ป่วย/ญาติ", @"night", true)
                },
                @"ประเมินผลลัพธ์ (NOC Evaluation): ทางเดินหายใจโล่งดีไม่มี Stridor/Wheezing, SpO2 97-99%, สัญญาณชีพคงที่ BP ปกติ ผื่นลมพิษและอาการบวมยุบลง ไม่เกิดภาวะ Biphasic reaction ซ้ำ และบันทึกแจ้งเตือนประวัติแพ้ยาในระบบเรียบร้อยแล้ว"
            ));
            return list;
        }
    }
}
