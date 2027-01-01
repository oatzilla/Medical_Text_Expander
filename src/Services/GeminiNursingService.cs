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
    // =========================================================================
    // Local-Only Google Gemini AI Nursing Assistant (v2.3.0 - Desktop Only)
    // =========================================================================
    public class GeminiResult {
        public bool Success { get; set; }
        public string Text { get; set; }
        public string ErrorMessage { get; set; }
        public long ElapsedMs { get; set; }
    }

    public static class GeminiNursingService {
        public const string DefaultModel = "gemini-3.5-flash-lite";

        public static readonly string[] PresetModels = new string[] {
            "gemini-3.5-flash-lite",
            "gemini-flash-lite-latest",
            "gemini-3.1-flash-lite",
            "gemini-3.5-flash",
            "gemini-2.5-flash"
        };

        public static string DetectPossiblePhiWarning(string text) {
            if (string.IsNullOrEmpty(text)) return null;
            List<string> hits = new List<string>();
            if (Regex.IsMatch(text, @"\bHN\s*[:.#\-]?\s*\d{4,}\b", RegexOptions.IgnoreCase)) {
                hits.Add("หมายเลข HN");
            }
            if (Regex.IsMatch(text, @"\b\d{13}\b") || Regex.IsMatch(text, @"\b\d-\d{4}-\d{5}-\d{2}-\d\b")) {
                hits.Add("เลขประจำตัวประชาชน 13 หลัก");
            }
            if (Regex.IsMatch(text, @"\b0[689]\d[- ]?\d{3}[- ]?\d{4}\b")) {
                hits.Add("เบอร์โทรศัพท์");
            }
            if (Regex.IsMatch(text, @"(?:^|[\s,])(?:นาย|นางสาว|นาง|น\.ส\.|ด\.ช\.|ด\.ญ\.)\s*[ก-๙]{2,}")) {
                hits.Add("คำนำหน้าและชื่อผู้ป่วย");
            }
            if (hits.Count == 0) return null;
            return string.Join(", ", hits.ToArray());
        }

        public static string StripPossiblePhi(string text) {
            if (string.IsNullOrEmpty(text)) return "";
            string s = text;
            s = Regex.Replace(s, @"\bHN\s*[:.#\-]?\s*\d{4,}\b", "HN [ซ่อน]", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"\b\d-\d{4}-\d{5}-\d{2}-\d\b", "[ซ่อนเลขบัตร]");
            s = Regex.Replace(s, @"\b\d{13}\b", "[ซ่อนเลขบัตร]");
            s = Regex.Replace(s, @"\b0[689]\d[- ]?\d{3}[- ]?\d{4}\b", "[ซ่อนเบอร์โทร]");
            s = Regex.Replace(s, @"(?:^|[\s,])(?:นาย|นางสาว|นาง|น\.ส\.|ด\.ช\.|ด\.ญ\.)\s*[ก-๙]+(?:\s+[ก-๙]+)?", " ผู้ป่วย");
            return s.Trim();
        }

        public static GeminiResult GenerateNursingPlan(string apiKey, string model, string patientProblem, int formatIndex, int detailIndex, int diagCountIndex = 0) {
            Stopwatch sw = Stopwatch.StartNew();
            GeminiResult res = new GeminiResult();

            string key = (apiKey ?? "").Trim();
            if (string.IsNullOrEmpty(key)) {
                res.Success = false;
                res.ErrorMessage = "ยังไม่ได้ตั้งค่า Google Gemini API Key กรุณากดปุ่ม [⚙️ ตั้งค่า API Key] ด้านบนขวาเพื่อใส่คีย์ก่อนใช้งานครับ";
                return res;
            }

            string mdl = string.IsNullOrWhiteSpace(model) ? DefaultModel : model.Trim();
            string cleanProblem = (patientProblem ?? "").Trim();
            if (string.IsNullOrEmpty(cleanProblem)) {
                res.Success = false;
                res.ErrorMessage = "กรุณาพิมพ์อาการหรือปัญหาของผู้ป่วยก่อนครับ";
                return res;
            }

            string systemPrompt = BuildSystemPrompt(formatIndex, detailIndex, diagCountIndex);
            string scopeInstruction = "กรุณาวิเคราะห์ปัญหาและภาวะเสี่ยงของผู้ป่วยอย่างรอบด้าน แล้วร่างข้อวินิจฉัยทางการพยาบาลแยกทีละข้อให้ครอบคลุมทุกปัญหาสำคัญที่พบ (เรียงตามลำดับความเร่งด่วน)";
            if (diagCountIndex == 1) {
                scopeInstruction = "กรุณาเลือกเฉพาะ 1 ข้อวินิจฉัยทางการพยาบาลหลักที่สำคัญและเร่งด่วนที่สุด แล้วร่างบันทึกตามรูปแบบที่กำหนด";
            } else if (diagCountIndex == 2) {
                scopeInstruction = "กรุณาร่างข้อวินิจฉัยทางการพยาบาล 2-3 ข้อหลักที่สำคัญที่สุด เรียงตามลำดับความเร่งด่วน";
            } else if (diagCountIndex == 3) {
                scopeInstruction = "กรุณาร่างข้อวินิจฉัยทางการพยาบาลอย่างละเอียด 4-6 ข้อ ให้ครอบคลุมทั้งปัญหาที่เกิดขึ้นจริงทั้งหมด (Actual) และภาวะแทรกซ้อน/ความเสี่ยงที่ต้องเฝ้าระวัง (Risk/Potential) เรียงตามลำดับความสำคัญ";
            }
            string userPrompt = "ข้อมูลอาการ/ปัญหาผู้ป่วย:\n" + cleanProblem + "\n\n" + scopeInstruction +
                "\nหมายเหตุสำคัญ: ในหัวข้อ Response / การประเมินผล ของแต่ละข้อวินิจฉัย ให้ประเมินผลลัพธ์สอดคล้องตรงตามกิจกรรมการพยาบาล (Action / NIC) ที่เขียนไว้ในข้อวินิจฉัยนั้นเท่านั้น ห้ามประเมินนอกเหนือจากกิจกรรมที่เขียน ให้เขียนเป็นข้อความประโยคต่อเนื่องกันไม่ต้องไล่เรียงเป็นข้อย่อย (-) และเว้นจุดสามจุด (...) สำหรับค่าที่วัดจริง";

            try {
                NetworkBootstrap.Initialize();

                string url = "https://generativelanguage.googleapis.com/v1beta/models/" + Uri.EscapeDataString(mdl) + ":generateContent";
                string payload = BuildRequestJson(systemPrompt, userPrompt, 0.3, 8192);
                byte[] bodyBytes = Encoding.UTF8.GetBytes(payload);

                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "POST";
                req.ContentType = "application/json; charset=utf-8";
                req.Headers["x-goog-api-key"] = key;
                req.KeepAlive = true;
                req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                req.Timeout = 90000;
                req.ReadWriteTimeout = 90000;
                req.ContentLength = bodyBytes.Length;

                using (Stream reqStream = req.GetRequestStream()) {
                    reqStream.Write(bodyBytes, 0, bodyBytes.Length);
                }

                string respJson = "";
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8)) {
                    respJson = sr.ReadToEnd();
                }

                sw.Stop();
                res.ElapsedMs = sw.ElapsedMilliseconds;

                string extracted = ExtractGeminiResponseText(respJson);
                if (string.IsNullOrWhiteSpace(extracted)) {
                    res.Success = false;
                    res.ErrorMessage = "AI ไม่ได้ส่งข้อความตอบกลับมา (อาจถูกบล็อกโดย Safety Filter หรือรูปแบบตอบกลับผิดพลาด) กรุณาลองปรับข้อความปัญหาแล้วลองใหม่ครับ";
                    return res;
                }

                res.Success = true;
                res.Text = SanitizeClinicalOutput(extracted);
                return res;
            } catch (WebException wex) {
                sw.Stop();
                res.ElapsedMs = sw.ElapsedMilliseconds;
                res.Success = false;
                res.ErrorMessage = FormatWebError(wex, mdl);
                return res;
            } catch (Exception ex) {
                sw.Stop();
                res.ElapsedMs = sw.ElapsedMilliseconds;
                res.Success = false;
                res.ErrorMessage = "เกิดข้อผิดพลาดในการเรียก Google Gemini API: " + ex.Message;
                return res;
            }
        }

        public static GeminiResult TestConnection(string apiKey, string model) {
            Stopwatch sw = Stopwatch.StartNew();
            GeminiResult res = new GeminiResult();
            string key = (apiKey ?? "").Trim();
            string mdl = string.IsNullOrWhiteSpace(model) ? DefaultModel : model.Trim();

            if (string.IsNullOrEmpty(key)) {
                res.Success = false;
                res.ErrorMessage = "กรุณากรอก Google Gemini API Key ก่อนทดสอบครับ";
                return res;
            }

            try {
                try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch {}

                string url = "https://generativelanguage.googleapis.com/v1beta/models/" + Uri.EscapeDataString(mdl) + ":generateContent";
                string payload = BuildRequestJson("ตอบสั้นๆ เพียงคำว่า OK", "ทดสอบการเชื่อมต่อ", 0.0, 64);
                byte[] bodyBytes = Encoding.UTF8.GetBytes(payload);

                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "POST";
                req.ContentType = "application/json; charset=utf-8";
                req.Headers["x-goog-api-key"] = key;
                req.Timeout = 20000;
                req.ReadWriteTimeout = 20000;
                req.ContentLength = bodyBytes.Length;

                using (Stream reqStream = req.GetRequestStream()) {
                    reqStream.Write(bodyBytes, 0, bodyBytes.Length);
                }

                string respJson = "";
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8)) {
                    respJson = sr.ReadToEnd();
                }

                sw.Stop();
                res.ElapsedMs = sw.ElapsedMilliseconds;
                string txt = ExtractGeminiResponseText(respJson);
                res.Success = true;
                res.Text = string.IsNullOrWhiteSpace(txt) ? "OK" : txt.Trim();
                return res;
            } catch (WebException wex) {
                sw.Stop();
                res.ElapsedMs = sw.ElapsedMilliseconds;
                res.Success = false;
                res.ErrorMessage = FormatWebError(wex, mdl);
                return res;
            } catch (Exception ex) {
                sw.Stop();
                res.ElapsedMs = sw.ElapsedMilliseconds;
                res.Success = false;
                res.ErrorMessage = "ทดสอบไม่สำเร็จ: " + ex.Message;
                return res;
            }
        }

        public static GeminiResult GenerateWardHandoverBrief(string apiKey, string model, string pdpaSafeWardText) {
            GeminiResult res = new GeminiResult();
            Stopwatch sw = Stopwatch.StartNew();
            string key = (apiKey ?? "").Trim();
            if (string.IsNullOrEmpty(key)) {
                res.Success = false;
                res.ErrorMessage = "ยังไม่ได้ตั้งค่า Google Gemini API Key";
                return res;
            }
            string mdl = string.IsNullOrWhiteSpace(model) ? DefaultModel : model.Trim();
            string sys = "คุณคือหัวหน้าเวรพยาบาลวิชาชีพ ช่วยสรุปจุดเฝ้าระวังสำคัญทั้งหอผู้ป่วยจากการส่งเวร (Ward Safety Briefing) เป็นภาษาไทยกระชับ ไม่มี Markdown (**, ##) แบ่งเป็น 3 หัวข้อสั้นๆ: 1) เคสเฝ้าระวังใกล้ชิด/ความเสี่ยงสูง 2) เคสเตรียมผ่าตัด/NPO/รอผลตรวจ 3) ข้อควรระวังสำคัญสำหรับเวรถัดไป โดยระบุเฉพาะเลขเตียง ห้ามระบุชื่อผู้ป่วยหรือ HN";
            string usr = "ข้อมูลสรุปเตียงในวอร์ด:\n" + (pdpaSafeWardText ?? "");
            try {
                NetworkBootstrap.Initialize();
                string url = "https://generativelanguage.googleapis.com/v1beta/models/" + Uri.EscapeDataString(mdl) + ":generateContent";
                string payload = BuildRequestJson(sys, usr, 0.2, 2048);
                byte[] bodyBytes = Encoding.UTF8.GetBytes(payload);
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "POST";
                req.ContentType = "application/json; charset=utf-8";
                req.Headers["x-goog-api-key"] = key;
                req.KeepAlive = true;
                req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                req.Timeout = 60000;
                req.ReadWriteTimeout = 60000;
                req.ContentLength = bodyBytes.Length;
                using (Stream reqStream = req.GetRequestStream()) reqStream.Write(bodyBytes, 0, bodyBytes.Length);
                string respJson = "";
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8)) respJson = sr.ReadToEnd();
                sw.Stop();
                res.ElapsedMs = sw.ElapsedMilliseconds;
                string extracted = ExtractGeminiResponseText(respJson);
                if (string.IsNullOrWhiteSpace(extracted)) {
                    res.Success = false;
                    res.ErrorMessage = "AI ไม่สามารถสรุปข้อมูลได้ในขณะนี้";
                    return res;
                }
                res.Success = true;
                res.Text = SanitizeClinicalOutput(extracted);
                return res;
            } catch (WebException wex) {
                sw.Stop();
                res.ElapsedMs = sw.ElapsedMilliseconds;
                res.Success = false;
                res.ErrorMessage = FormatWebError(wex, mdl);
                return res;
            } catch (Exception ex) {
                sw.Stop();
                res.ElapsedMs = sw.ElapsedMilliseconds;
                res.Success = false;
                res.ErrorMessage = "เกิดข้อผิดพลาด: " + ex.Message;
                return res;
            }
        }

        private static string BuildSystemPrompt(int formatIndex, int detailIndex, int diagCountIndex) {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("คุณคือพยาบาลวิชาชีพชำนาญการประจำหอผู้ป่วยในโรงพยาบาลไทย ทำหน้าที่ช่วยร่างแผนการพยาบาลและบันทึกทางการพยาบาลอย่างถูกต้องตามหลักวิชาการพยาบาลและมาตรฐานสากล (Focus Charting DAR / NANDA-I / NIC / NOC)");
            sb.AppendLine();
            sb.AppendLine("กฎบังคับที่ต้องปฏิบัติอย่างเคร่งครัด:");
            sb.AppendLine("1. เขียนเป็นภาษาไทยทางการแพทย์-การพยาบาลที่กระชับ เป็นมืออาชีพ และใช้ศัพท์ทางการแพทย์ภาษาอังกฤษในวงเล็บเฉพาะคำมาตรฐาน");
            sb.AppendLine("2. ห้ามใช้สัญลักษณ์ Markdown เช่น **, ##, ###, ``` และห้ามใช้เครื่องหมาย Backslash (\\) โดยเด็ดขาด ให้ใช้ข้อความธรรมดา (Plain Text) ที่วางลงระบบ HIS/e-PHIS ได้ทันที");
            sb.AppendLine("3. ห้ามแต่งเติมหรือสมมติค่าสัญญาณชีพ ผลแล็บ ปริมาณสารน้ำ หรือข้อมูลที่ผู้ใช้ไม่ได้ระบุ หากไม่มีข้อมูลให้เว้นช่องด้วยจุดสามจุด (...) เช่น BP .../... mmHg, T ... °C, Pain score .../10 เพื่อให้พยาบาลกรอกตามจริง");
            sb.AppendLine("4. แยกกิจกรรมการพยาบาลเป็นข้อๆ ทีละบรรทัด ขึ้นต้นด้วย \"- \" เพื่อให้พยาบาลอ่านง่ายและเลือกคัดลอกได้สะดวก");
            sb.AppendLine("5. ไม่ต้องเขียนคำทักทาย คำนำ หรือคำลงท้าย ให้แสดงเฉพาะเนื้อหาบันทึกการพยาบาลที่พร้อมใช้งานทันที");
            sb.AppendLine("6. ขอบเขตหน้าที่พยาบาลด้านการทำแผลของโรงพยาบาล (บังคับเคร่งครัด): พยาบาลไม่ได้เป็นผู้ทำแผลผ่าตัด ห้ามเขียนกิจกรรมให้พยาบาลทำแผลผ่าตัด ล้างแผลผ่าตัด หรือเปลี่ยนผ้าปิดแผลผ่าตัด ให้เขียนเฉพาะการสังเกตและประเมินแผลผ่าตัด (ดูความแห้งสะอาดของผ้าปิดแผล เลือด/สารคัดหลั่งซึม อาการปวด บวม แดง ร้อน กลิ่นผิดปกติ ระวังไม่ให้แผลเปียกน้ำ และรายงานแพทย์เมื่อพบความผิดปกติ) ส่วนการทำแผล (Wound dressing) ให้ระบุเป็นกิจกรรมการพยาบาลเฉพาะกรณีแผลกดทับ (Pressure injury) เท่านั้น");

            if (detailIndex == 1) {
                sb.AppendLine("7. ระดับความละเอียดต่อข้อวินิจฉัย: กระชับสั้น เน้นใจความสำคัญ 3-5 ข้อต่อหัวข้อ เหมาะสำหรับบันทึกด่วนใน e-PHIS");
            } else if (detailIndex == 2) {
                sb.AppendLine("7. ระดับความละเอียดต่อข้อวินิจฉัย: ละเอียดครบถ้วน ครอบคลุมการประเมิน การปฏิบัติการพยาบาล การให้ยา/หัตถการตามแผน การเฝ้าระวังภาวะแทรกซ้อน และการให้ความรู้ผู้ป่วย/ญาติ");
            } else {
                sb.AppendLine("7. ระดับความละเอียดต่อข้อวินิจฉัย: มาตรฐานหอผู้ป่วย ครอบคลุมชัดเจน 5-7 ข้อ อ่านง่ายนำไปใช้ได้จริง");
            }

            if (diagCountIndex == 1) {
                sb.AppendLine("8. จำนวนข้อวินิจฉัย: สร้างเฉพาะ 1 ข้อวินิจฉัยหลักที่สำคัญและเร่งด่วนที่สุดเท่านั้น");
            } else if (diagCountIndex == 2) {
                sb.AppendLine("8. จำนวนข้อวินิจฉัย: ต้องสร้างแยกเป็น 2-3 ข้อวินิจฉัยทางการพยาบาลสำคัญที่ครอบคลุมอาการหลัก เรียงตามลำดับความเร่งด่วน (ห้ามยุบรวมหลายปัญหาไว้ในข้อเดียว)");
            } else if (diagCountIndex == 3) {
                sb.AppendLine("8. จำนวนข้อวินิจฉัย: ต้องสร้างแยกเป็น 4-6 ข้อวินิจฉัยทางการพยาบาลอย่างครอบคลุม ทั้งปัญหาที่เกิดขึ้นจริงทั้งหมด (Actual Diagnoses) และภาวะเสี่ยง/ภาวะแทรกซ้อนที่ต้องเฝ้าระวัง (Risk/Potential Diagnoses เช่น การติดเชื้อ ภาวะช็อก พลัดตกหกล้ม แผลกดทับ สำลัก DVT สมดุลสารน้ำ-เกลือแร่ การเคลื่อนไหว การพร่องความรู้/วิตกกังวล) เรียงตามลำดับความเร่งด่วน ห้ามยุบรวมหลายปัญหาไว้ในข้อเดียว");
            } else {
                sb.AppendLine("8. จำนวนข้อวินิจฉัย: ต้องวิเคราะห์ปัญหาผู้ป่วยแบบองค์รวมและสร้างแยกเป็นหลายข้อวินิจฉัยให้ครอบคลุมทุกปัญหาและภาวะเสี่ยงสำคัญที่เกี่ยวข้องกับเคสนี้ (โดยทั่วไป 3-5 ข้อวินิจฉัย หรือตามความเหมาะสมของอาการ) เรียงตามลำดับความเร่งด่วนทางคลินิก (ABC/Hemodynamic -> ปวด/ติดเชื้อ/ภาวะแทรกซ้อนเฉียบพลัน -> ความปลอดภัย/การเคลื่อนไหว/ฟื้นฟู/การดูแลตนเอง/ความรู้) ห้ามยุบรวมหลายปัญหาไว้ในข้อเดียว");
            }

            sb.AppendLine("9. การประเมินผล (Response / Evaluation) ต้องประเมินสอดคล้องตรงตามกิจกรรมการพยาบาล (Action / NIC) ที่เขียนไว้ด้านบนเท่านั้น (บังคับเคร่งครัด): ทุกประเด็นใน Response ต้องเป็นการประเมินผลลัพธ์ที่เกิดจากกิจกรรมที่ระบุไว้ใน Action ของข้อวินิจฉัยนั้นๆ อย่างครบถ้วน (เช่น หากใน Action มีการให้ยา/ประคบเย็น/จัดท่า/วัด V/S/ตรวจ CMS/สังเกตแผล/ดูแลสายระบาย/สอนท่าบริหาร ใน Response ต้องประเมินผลของแต่ละกิจกรรมนั้นครบโดยเว้น ... ให้พยาบาลเติมค่าจริง) ห้ามเขียนประเมินผลในสิ่งที่ไม่ได้ระบุไว้ใน Action โดยเด็ดขาด และให้เขียนเป็นข้อความประโยคต่อเนื่องกันในบรรทัดเดียวหรือย่อหน้าเดียว ห้ามไล่เรียงเป็นข้อย่อย \"- \" หรือเลขข้อในส่วน Response");

            sb.AppendLine();
            bool multiDiag = (diagCountIndex != 1);
            if (multiDiag) {
                sb.AppendLine("โครงสร้างการแบ่งหลายข้อวินิจฉัย (บังคับใช้กับทุกข้อ):");
                sb.AppendLine("- ขึ้นต้นแต่ละข้อวินิจฉัยด้วยบรรทัดหัวข้อ: [ข้อวินิจฉัยที่ 1], [ข้อวินิจฉัยที่ 2], [ข้อวินิจฉัยที่ 3], ... ตามลำดับ");
                sb.AppendLine("- คั่นระหว่างแต่ละข้อวินิจฉัยด้วยบรรทัดว่างและเส้นคั่น: ----------------------------------------");
                sb.AppendLine();
            }

            if (formatIndex == 3) {
                sb.AppendLine("รูปแบบผลลัพธ์ (สรุปส่งเวร SBAR ประจำเตียง):");
                sb.AppendLine("S (Situation): [อาการปัจจุบัน ปัญหาหลัก และสัญญาณชีพล่าสุด เว้น ... สำหรับค่าที่ไม่ได้ระบุ]");
                sb.AppendLine("B (Background): [การวินิจฉัย โรคประจำตัว การผ่าตัด/หัตถการ และประวัติสำคัญ]");
                sb.AppendLine("A (Assessment): [การประเมินอาการสำคัญ ภาวะเสี่ยงที่ต้องเฝ้าระวัง แผล/สายระบาย/CMS]");
                sb.AppendLine("R (Recommendation): [แผนการดูแลต่อเนื่อง สิ่งที่เวรถัดไปต้องติดตาม ยา/Lab/X-ray/NPO/D/C]");
            } else if (formatIndex == 1) {
                sb.AppendLine("รูปแบบผลลัพธ์ของแต่ละข้อวินิจฉัย (Focus Charting DAR แยก 3 เวร):");
                if (multiDiag) sb.AppendLine("[ข้อวินิจฉัยที่ 1]");
                sb.AppendLine("Focus: [ระบุข้อวินิจฉัยทางการพยาบาลเป็นภาษาไทย พร้อมชื่อภาษาอังกฤษในวงเล็บ]");
                sb.AppendLine("Goal: [ระบุเป้าหมายและเกณฑ์การประเมินผลที่วัดได้ชัดเจน]");
                sb.AppendLine("Data: [สรุปข้อมูลสนับสนุนที่เกี่ยวข้องกับข้อวินิจฉัยนี้ และเว้น ... สำหรับค่า V/S ที่ไม่ได้ระบุ]");
                sb.AppendLine("Action:");
                sb.AppendLine("[☀️ เวรเช้า]");
                sb.AppendLine("- ...");
                sb.AppendLine("[⛅ เวรบ่าย]");
                sb.AppendLine("- ...");
                sb.AppendLine("[🌙 เวรดึก]");
                sb.AppendLine("- ...");
                sb.AppendLine("Response: [เขียนประเมินผลลัพธ์เป็นข้อความประโยคต่อเนื่องกันให้สอดคล้องตรงตามกิจกรรมที่เขียนไว้ใน Action ด้านบนเท่านั้น ไม่ต้องแยกเป็นข้อย่อย (-) และเว้น ... สำหรับค่าที่วัดจริง]");
            } else if (formatIndex == 2) {
                sb.AppendLine("รูปแบบผลลัพธ์ของแต่ละข้อวินิจฉัย (แผนการพยาบาลมาตรฐาน NANDA-I / NIC / NOC):");
                if (multiDiag) sb.AppendLine("[ข้อวินิจฉัยที่ 1]");
                sb.AppendLine("ข้อวินิจฉัยทางการพยาบาล (NANDA-I): [ระบุข้อวินิจฉัยภาษาไทยและภาษาอังกฤษพร้อมรหัส NANDA-I หากทราบ]");
                sb.AppendLine("ข้อมูลสนับสนุน (Defining Characteristics / Risk Factors):");
                sb.AppendLine("- ...");
                sb.AppendLine("เป้าหมายและเกณฑ์ผลลัพธ์ (NOC):");
                sb.AppendLine("- ...");
                sb.AppendLine("กิจกรรมการพยาบาล (NIC):");
                sb.AppendLine("- ...");
                sb.AppendLine("การประเมินผลการพยาบาล (Evaluation / Response): [เขียนประเมินผลลัพธ์เป็นข้อความประโยคต่อเนื่องกันให้สอดคล้องตรงตามกิจกรรมการพยาบาล (NIC) ด้านบนเท่านั้น ไม่ต้องแยกเป็นข้อย่อย (-) และเว้น ... สำหรับค่าที่วัดจริง]");
            } else {
                sb.AppendLine("รูปแบบผลลัพธ์ของแต่ละข้อวินิจฉัย (Focus Charting DAR มาตรฐาน):");
                if (multiDiag) sb.AppendLine("[ข้อวินิจฉัยที่ 1]");
                sb.AppendLine("Focus: [ระบุข้อวินิจฉัยทางการพยาบาลเป็นภาษาไทย พร้อมชื่อภาษาอังกฤษในวงเล็บ]");
                sb.AppendLine("Goal: [ระบุเป้าหมายและเกณฑ์การประเมินผลที่วัดได้ชัดเจน]");
                sb.AppendLine("Data: [สรุปข้อมูลสนับสนุนที่เกี่ยวข้องกับข้อวินิจฉัยนี้ และเว้น ... สำหรับค่า V/S ที่ไม่ได้ระบุ]");
                sb.AppendLine("Action:");
                sb.AppendLine("- ...");
                sb.AppendLine("Response: [เขียนประเมินผลลัพธ์เป็นข้อความประโยคต่อเนื่องกันให้สอดคล้องตรงตามกิจกรรมที่เขียนไว้ใน Action ด้านบนเท่านั้น ไม่ต้องแยกเป็นข้อย่อย (-) และเว้น ... สำหรับค่าที่วัดจริง]");
            }

            return sb.ToString();
        }

        private static string BuildRequestJson(string systemPrompt, string userPrompt, double temperature, int maxTokens) {
            StringBuilder sb = new StringBuilder();
            sb.Append("{");
            if (!string.IsNullOrEmpty(systemPrompt)) {
                sb.Append("\"systemInstruction\":{\"parts\":[{\"text\":\"");
                sb.Append(SupabaseSyncClient.EscapeJson(systemPrompt));
                sb.Append("\"}]},");
            }
            sb.Append("\"contents\":[{\"role\":\"user\",\"parts\":[{\"text\":\"");
            sb.Append(SupabaseSyncClient.EscapeJson(userPrompt));
            sb.Append("\"}]}],");
            sb.Append("\"generationConfig\":{");
            sb.Append("\"temperature\":" + temperature.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + ",");
            sb.Append("\"maxOutputTokens\":" + maxTokens.ToString(System.Globalization.CultureInfo.InvariantCulture));
            sb.Append("}}");
            return sb.ToString();
        }

        private static string FormatWebError(WebException wex, string model) {
            int statusCode = 0;
            string errBody = "";
            try {
                HttpWebResponse errResp = wex.Response as HttpWebResponse;
                if (errResp != null) {
                    statusCode = (int)errResp.StatusCode;
                    using (Stream s = errResp.GetResponseStream()) {
                        if (s != null) {
                            using (StreamReader sr = new StreamReader(s, Encoding.UTF8)) {
                                errBody = sr.ReadToEnd();
                            }
                        }
                    }
                }
            } catch {}

            string apiMsg = ExtractJsonStringProperty(errBody, "message");
            if (statusCode == 400 && !string.IsNullOrEmpty(apiMsg) && apiMsg.IndexOf("API key", StringComparison.OrdinalIgnoreCase) >= 0) {
                return "API Key ไม่ถูกต้อง (HTTP 400): กรุณาตรวจสอบ Google Gemini API Key ในหน้าตั้งค่าอีกครั้ง\r\nรายละเอียด: " + apiMsg;
            }
            if (statusCode == 401 || statusCode == 403) {
                return "สิทธิ์การใช้งาน API Key ไม่ผ่าน (HTTP " + statusCode + "): กรุณาตรวจสอบว่าเปิดใช้งาน Generative Language API และคีย์ถูกต้อง\r\nรายละเอียด: " + apiMsg;
            }
            if (statusCode == 404) {
                return "ไม่พบโมเดล '" + model + "' (HTTP 404): กรุณาลองเปลี่ยนชื่อโมเดลเป็น gemini-3.5-flash-lite ในหน้าตั้งค่า\r\nรายละเอียด: " + apiMsg;
            }
            if (statusCode == 429) {
                return "ใช้งานเกินโควตาชั่วคราว (HTTP 429 Rate Limit): กรุณารอสัก 15-30 วินาทีแล้วลองใหม่ หรือสลับไปใช้โมเดล gemini-3.5-flash-lite\r\nรายละเอียด: " + apiMsg;
            }
            if (statusCode > 0) {
                return "Google Gemini API ตอบกลับผิดพลาด (HTTP " + statusCode + "): " + (!string.IsNullOrEmpty(apiMsg) ? apiMsg : wex.Message);
            }
            return "ไม่สามารถเชื่อมต่อ Google Gemini API ได้ (ตรวจสอบอินเทอร์เน็ต/Proxy ของโรงพยาบาล): " + wex.Message;
        }

        public static string ExtractGeminiResponseText(string json) {
            if (string.IsNullOrEmpty(json)) return "";
            int candIdx = FindJsonPropertyValueStart(json, "candidates", 0);
            if (candIdx < 0) return "";
            int partsIdx = FindJsonPropertyValueStart(json, "parts", candIdx);
            if (partsIdx < 0) return "";
            int arrStart = json.IndexOf('[', partsIdx);
            if (arrStart < 0) return "";

            StringBuilder result = new StringBuilder();
            int i = arrStart + 1;
            int len = json.Length;
            int arrayDepth = 1;

            while (i < len && arrayDepth > 0) {
                char c = json[i];
                if (c == '"') {
                    i = SkipJsonString(json, i);
                    continue;
                }
                if (c == '[') {
                    arrayDepth++;
                    i++;
                    continue;
                }
                if (c == ']') {
                    arrayDepth--;
                    i++;
                    continue;
                }
                if (c == '{' && arrayDepth == 1) {
                    int objEnd = FindMatchingBrace(json, i);
                    if (objEnd < 0) break;
                    string partObj = json.Substring(i, objEnd - i + 1);
                    if (!IsThoughtPart(partObj)) {
                        string txt = ExtractJsonStringProperty(partObj, "text");
                        if (!string.IsNullOrEmpty(txt)) {
                            if (result.Length > 0) result.Append("\n");
                            result.Append(txt);
                        }
                    }
                    i = objEnd + 1;
                    continue;
                }
                i++;
            }

            return result.ToString().Trim();
        }

        private static bool IsThoughtPart(string partObj) {
            int valIdx = FindJsonPropertyValueStart(partObj, "thought", 0);
            if (valIdx < 0) return false;
            int k = valIdx;
            while (k < partObj.Length && char.IsWhiteSpace(partObj[k])) k++;
            return (k + 4 <= partObj.Length && partObj.Substring(k, 4) == "true");
        }

        private static int FindJsonPropertyValueStart(string json, string propName, int startIndex) {
            if (string.IsNullOrEmpty(json) || string.IsNullOrEmpty(propName)) return -1;
            int len = json.Length;
            int i = startIndex;
            while (i < len) {
                if (json[i] == '"') {
                    int strStart = i + 1;
                    int strEnd = SkipJsonString(json, i) - 1;
                    if (strEnd < strStart) break;
                    string key = json.Substring(strStart, strEnd - strStart);
                    int next = strEnd + 1;
                    while (next < len && char.IsWhiteSpace(json[next])) next++;
                    if (next < len && json[next] == ':') {
                        if (key == propName) {
                            int valPos = next + 1;
                            while (valPos < len && char.IsWhiteSpace(json[valPos])) valPos++;
                            return valPos;
                        }
                        i = next + 1;
                        continue;
                    }
                    i = strEnd + 1;
                    continue;
                }
                i++;
            }
            return -1;
        }

        public static string ExtractJsonStringProperty(string json, string propName) {
            int valPos = FindJsonPropertyValueStart(json, propName, 0);
            if (valPos < 0 || valPos >= json.Length || json[valPos] != '"') return "";
            int strEnd = SkipJsonString(json, valPos) - 1;
            if (strEnd <= valPos) return "";
            string raw = json.Substring(valPos + 1, strEnd - valPos - 1);
            return SupabaseSyncClient.UnescapeJsonRaw(raw);
        }

        private static int SkipJsonString(string json, int quoteIndex) {
            int i = quoteIndex + 1;
            int len = json.Length;
            while (i < len) {
                char c = json[i];
                if (c == '\\') {
                    i += 2;
                    continue;
                }
                if (c == '"') {
                    return i + 1;
                }
                i++;
            }
            return len;
        }

        private static int FindMatchingBrace(string json, int openBraceIndex) {
            int depth = 0;
            int i = openBraceIndex;
            int len = json.Length;
            while (i < len) {
                char c = json[i];
                if (c == '"') {
                    i = SkipJsonString(json, i);
                    continue;
                }
                if (c == '{') depth++;
                else if (c == '}') {
                    depth--;
                    if (depth == 0) return i;
                }
                i++;
            }
            return -1;
        }

        private static string SanitizeClinicalOutput(string raw) {
            if (string.IsNullOrEmpty(raw)) return "";
            string s = raw.Trim();
            // Strip accidental markdown fences
            if (s.StartsWith("```")) {
                int firstNl = s.IndexOf('\n');
                if (firstNl > 0) s = s.Substring(firstNl + 1);
            }
            if (s.EndsWith("```")) {
                s = s.Substring(0, s.Length - 3);
            }
            // Strip accidental markdown bold markers and backslashes
            s = s.Replace("**", "");
            s = s.Replace("\\", "/");
            s = BedNotesManager.NormalizeNewlines(s.Trim());
            return s;
        }
    }
}
