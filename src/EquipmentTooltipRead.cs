using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace MapleOverlay
{
    internal sealed partial class OverlayForm
    {
        private EquipmentWebReader equipmentWeb;
        private static bool CategoryAnchor(string text)
        {
            return Regex.IsMatch(text ?? "", @"(?i)\b(?:category|type)\s*[:：]");
        }
        // Locate each tooltip independently. Font height supplies the unit for row and
        // column spacing, including when two compared items are visible side by side.
        private static List<Rectangle> EquipmentReadRegions(OcrResult first, Size size, float scale)
        {
            var regions = new List<Rectangle>();
            foreach (OcrLine anchor in first.Lines) {
                bool category = CategoryAnchor(anchor.Text);
                bool slots = Regex.IsMatch(anchor.Text ?? "", @"(?i)(upgrades? available|(?:r|[;: ]?[nq])emaining\s+enhan[a-z&]{3,})");
                bool inferred = !category && !slots;
                if (inferred && (!Regex.IsMatch(anchor.Text ?? "", @"[+−-]\s*\d") || EquipmentRowQuality(anchor)==0)) continue;
                RectangleF a = OcrLineBoundsOf(anchor);
                if (a.Height <= 0) continue;
                RectangleF body = a;
                int nearby = 0;
                bool requirementAbove=false;
                foreach (OcrLine line in first.Lines) {
                    if (line == anchor) continue;
                    RectangleF b = OcrLineBoundsOf(line);
                    float dy = (b.Top-a.Top)/a.Height;
                    if (dy < -1 && dy > -36 && b.Left > a.Left+2*a.Height && b.Left < a.Left+19*a.Height &&
                        Regex.IsMatch(line.Text ?? "",@"(?i)\b(?:req|aeq|reo|aeo)\s*(?:lev|str|dex|int|luk|oex)")) requirementAbove=true;
                    if (Math.Abs(b.Left-a.Left)>2.8f*a.Height || (inferred ? Math.Abs(dy)>25 : category ? dy < 0 || dy > 36 : dy > 0 || dy < -36)) continue;
                    bool namedStat = slots && Regex.IsMatch(line.Text??"", @"(?i)\b(?:weapon\s*def|magic\s*def|evasion|speed|jump|max[.]?mp)\b");
                    if (!namedStat && !CategoryAnchor(line.Text) && !(EquipmentRowQuality(line)>0 && Regex.IsMatch(line.Text??"", @"[+−-]\s*\d|(?i:DEF|upgrades|enhancement)"))) continue;
                    if (Regex.IsMatch(line.Text ?? "",@"(?i)\b(?:req|aeq|reo)\s")) continue;
                    nearby++;
                    body = RectangleF.Union(body,b);
                }
                if (inferred ? nearby < 1 || !requirementAbove : nearby < 2) continue;
                float h = a.Height;
                if (inferred) body.Inflate(0,h*2);
                float left = Math.Max(0, (body.Left-1.8f*h)/scale);
                float top = Math.Max(0, (body.Top-20*h)/scale);
                float right = Math.Min(size.Width, Math.Max(body.Right+h,body.Left+20*h)/scale);
                float bottom = Math.Min(size.Height, (body.Bottom+1.8f*h)/scale);
                Rectangle box = Rectangle.Intersect(new Rectangle(Point.Empty,size), Rectangle.Ceiling(RectangleF.FromLTRB(left,top,right,bottom)));
                if (box.Width < 40 || box.Height < 40 || (long)box.Width*box.Height>1600000) continue;
                if (size.Width-box.Width < 7*h/scale && size.Height-box.Height < 9*h/scale)
                    box=new Rectangle(Point.Empty,size);
                bool duplicate = false;
                foreach (Rectangle prior in regions) {
                    Rectangle overlap = Rectangle.Intersect(prior,box);
                    if ((long)overlap.Width*overlap.Height > 0.6*Math.Min((long)prior.Width*prior.Height,(long)box.Width*box.Height)) duplicate = true;
                }
                if (!duplicate) regions.Add(box);
                if (regions.Count == 2) break;
            }
            return regions;
        }

        // Only complete labeled values compete. Prefer literal digits to OCR lookalikes.
        // Never replace a full signed/parenthesized value with a shorter numeric fragment.
        private static int EquipmentRowQuality(OcrLine row)
        {
            int score = 0;
            foreach (EquipmentField f in EquipmentFieldGrammar.Parse(row.Text,true)) {
                if (!f.HasValue) continue;
                int end = f.ValueStart + f.ValueLength;
                if (Regex.IsMatch(f.RawValue.Trim(),@",$")) return 0;
                if (end < row.Text.Length && Regex.IsMatch(row.Text.Substring(end),@"^\s*[+%()\d-]")) return 0;
                int s = 2;
                if (Regex.IsMatch(f.RawValue,@"^[\d\s+%.,()\-−]+$")) s += 6;
                if (Regex.IsMatch(f.RawValue,@"^\s*[+\-−]")) s += 2;
                if (f.RawValue.Contains("(") && f.RawValue.Contains(")")) s += 4;
                if (f.RawValue.Contains("%")) s += 2;
                score += s;
            }
            return score;
        }
        // Border and icon fragments may sit in the same browser OCR line. Keep only
        // measured words covering the observed field/value spans before matching rows.
        private static OcrLine FieldWords(OcrLine line)
        {
            List<EquipmentField> fields = EquipmentFieldGrammar.Parse(line.Text,true);
            if (fields.Count == 0) return null;
            int left = line.Text.Length, right = 0;
            foreach (EquipmentField field in fields) {
                if (!field.HasValue) continue;
                left=Math.Min(left,field.Start);
                right=Math.Max(right,field.ValueStart+field.ValueLength);
            }
            if (right<=left) return null;
            string tail=line.Text.Substring(right);
            if (Regex.IsMatch(tail,@"[0-9%()+−-]")) return null;
            OcrLine clean = new OcrLine();
            int pos=0;
            foreach (OcrWord word in line.Words) {
                if (pos<right && pos+word.Text.Length>left) clean.Words.Add(word);
                pos+=word.Text.Length+1;
            }
            clean.Text=String.Join(" ",clean.Words.ConvertAll(delegate(OcrWord w){return w.Text;}));
            return clean.Words.Count==0?null:clean;
        }

        private static readonly Regex UpgradeTitle = new Regex(@"^\W*(?<name>[A-Za-z][A-Za-z0-9 '’-]{3,}?)\s*\(\s*\+\s*\d+\s*\)\W*$");
        private static void ConsiderEquipmentTitle(List<OcrLine> rows, OcrLine candidate)
        {
            Match name = UpgradeTitle.Match(candidate.Text??"");
            if (!name.Success) return;
            RectangleF box = OcrLineBoundsOf(candidate);
            string key = TranslationStore.Normalize(name.Groups["name"].Value);
            for (int i=0;i<rows.Count;i++) {
                RectangleF prior=OcrLineBoundsOf(rows[i]);
                if (!prior.IntersectsWith(box) || Math.Abs(prior.Top+prior.Height/2-box.Top-box.Height/2)>prior.Height/2) continue;
                string old=rows[i].Text??"";
                if (UpgradeTitle.IsMatch(old) || TranslationStore.Normalize(old)!=key) continue;
                rows[i]=candidate; return;
            }
        }

        private static void ConsiderEquipmentRow(List<OcrLine> rows, OcrLine candidate)
        {
            int fresh = EquipmentRowQuality(candidate);
            if (fresh == 0) return;
            RectangleF box = OcrLineBoundsOf(candidate);
            var matches = new List<OcrLine>();
            foreach (OcrLine old in rows) {
                RectangleF b = OcrLineBoundsOf(old);
                float overlap = Math.Min(box.Right,b.Right)-Math.Max(box.Left,b.Left);
                if (overlap < Math.Min(box.Width,b.Width)*0.55f ||
                    Math.Abs((box.Top+box.Height/2)-(b.Top+b.Height/2))> Math.Min(box.Height,b.Height)*0.62f) continue;
                if (EquipmentRowQuality(old) >= fresh) return;
                matches.Add(old);
            }
            foreach (OcrLine old in matches) rows.Remove(old);
            rows.Add(candidate);
        }
        private async Task<OcrResult> ImproveEquipmentAsync(Bitmap source, float preparedScale, OcrResult first, CancellationToken token)
        {
            var regions = EquipmentReadRegions(first,source.Size,preparedScale);
            if (regions.Count==0) return first;
            if (equipmentWeb==null) equipmentWeb=new EquipmentWebReader();
            var rows=new List<OcrLine>(first.Lines);
            foreach (Rectangle region in regions)
            using (Bitmap crop=source.Clone(region,PixelFormat.Format32bppArgb)) {
                // Choose the sampling factor from the actual native glyph height.
                var heights=new List<float>();
                foreach(OcrLine line in first.Lines) {
                    RectangleF r=OcrLineBoundsOf(line);
                    if(region.Contains((int)(r.Left/preparedScale),(int)(r.Top/preparedScale)) &&
                        EquipmentRowQuality(line)>0) heights.Add(r.Height/preparedScale);
                }
                heights.Sort();
                float factor=heights.Count==0?2.5f:Math.Max(1.5f, Math.Min(2.5f,36f/heights[heights.Count/2]));
                float scale;
                using(Bitmap prepared=PrepareDetailForOcr(crop,factor,true,out scale)) {
                    OcrResult detail=await equipmentWeb.ReadAsync(Handle,prepared,token);
                    token.ThrowIfCancellationRequested();
                    if(detail==null) continue;
                    foreach(OcrLine line in detail.Lines) {
                        foreach(OcrWord w in line.Words) {
                            RectangleF b=w.BoundingRect;
                            w.BoundingRect=new RectangleF((region.X+b.X/scale)*preparedScale,(region.Y+b.Y/scale)*preparedScale,
                                b.Width/scale*preparedScale,b.Height/scale*preparedScale);
                        }
                        ConsiderEquipmentTitle(rows,line);
                        OcrLine fields=FieldWords(line);
                        if (fields!=null && EquipmentRowQuality(fields)>=8) ConsiderEquipmentRow(rows,fields);
                    }
                    Program.LogRuntimeEvent("equipment-web-read","region="+region+" lines="+detail.Lines.Count);
                }
            }
            var result=new OcrResult();
            rows.Sort(delegate(OcrLine a,OcrLine b){return OcrLineBoundsOf(a).Top.CompareTo(OcrLineBoundsOf(b).Top);});
            result.Lines.AddRange(rows);
            result.Text=String.Join(Environment.NewLine,rows.ConvertAll(delegate(OcrLine l){return l.Text;}));
            return result;
        }
    }
}
