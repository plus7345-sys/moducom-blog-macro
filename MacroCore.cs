using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace ModuBlog {
    public sealed class Post {
        public string FilePath, Title, BodyHtml, PlainText, Hash;
        public byte[] ImageBytes;
        public int Number;
        public static string Digest(byte[] bytes) {
            using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");
        }
        public static Post Load(string file, string sourceDirectory) {
            file = Path.GetFullPath(file);
            if (!String.Equals(Path.GetDirectoryName(file), Path.GetFullPath(sourceDirectory).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase)
                || !String.Equals(Path.GetExtension(file), ".html", StringComparison.OrdinalIgnoreCase)) throw new Exception("원고 폴더의 HTML만 사용할 수 있습니다.");
            byte[] bytes = File.ReadAllBytes(file);
            string html = Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF');
            var title = Regex.Match(html, @"<title\b[^>]*>([\s\S]*?)</title>", RegexOptions.IgnoreCase);
            var firstImage = Regex.Match(html, @"<img\b[^>]*\bsrc\s*=\s*[""']data:image/[^;""']+;base64,([^""']+)[""']", RegexOptions.IgnoreCase);
            if (!title.Success || !firstImage.Success) throw new Exception("제목 또는 첫 번째 내장 이미지를 찾을 수 없습니다.");
            string body = Regex.Match(html, @"<body\b[^>]*>([\s\S]*?)</body>", RegexOptions.IgnoreCase).Groups[1].Value;
            body = Regex.Replace(body, @"<(script|style|iframe|object)\b[^>]*>[\s\S]*?</\1>", "", RegexOptions.IgnoreCase);
            body = Regex.Replace(body, @"<h1\b[^>]*>[\s\S]*?</h1>|<img\b[^>]*>", "", RegexOptions.IgnoreCase);
            body = Regex.Replace(body, @"\s+on[a-z]+\s*=\s*(""[^""]*""|'[^']*')", "", RegexOptions.IgnoreCase);
            string plain = Regex.Replace(body, @"<br\s*/?>|</(?:p|div|li|h[1-6])\s*>", "\r\n", RegexOptions.IgnoreCase);
            plain = WebUtility.HtmlDecode(Regex.Replace(plain, "<[^>]+>", ""));
            plain = Regex.Replace(plain, @"(?:\r?\n\s*){3,}", "\r\n\r\n").Trim();
            int number = FileNumber(file);
            return new Post { FilePath=file, Title=WebUtility.HtmlDecode(Regex.Replace(title.Groups[1].Value, "<[^>]+>", "")).Trim(), BodyHtml=body.Trim(), PlainText=plain, ImageBytes=Convert.FromBase64String(firstImage.Groups[1].Value), Hash=Digest(bytes), Number=number };
        }
        public static int FileNumber(string file) {
            var m = Regex.Match(Path.GetFileName(file), @"^(?:모두컴카페_글_)?(\d+)_");
            return m.Success ? Int32.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : Int32.MaxValue;
        }
        public static byte[] HtmlClipboard(string fragment) {
            const string prefix = "<html><head><meta charset=\"utf-8\"></head><body><!--StartFragment-->";
            const string suffix = "<!--EndFragment--></body></html>";
            const string format = "Version:1.0\r\nStartHTML:{0:D10}\r\nEndHTML:{1:D10}\r\nStartFragment:{2:D10}\r\nEndFragment:{3:D10}\r\n";
            int start = Encoding.UTF8.GetByteCount(String.Format(format, 0, 0, 0, 0));
            int fs = start + Encoding.UTF8.GetByteCount(prefix);
            int fe = fs + Encoding.UTF8.GetByteCount(fragment);
            return Encoding.UTF8.GetBytes(String.Format(format,start,fe+Encoding.UTF8.GetByteCount(suffix),fs,fe)+prefix+fragment+suffix+"\0");
        }
        public Bitmap Image() {
            using (var stream = new MemoryStream(ImageBytes)) using (var image = System.Drawing.Image.FromStream(stream)) {
                var bitmap = new Bitmap(image.Width, image.Height, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
                using (var g = Graphics.FromImage(bitmap)) { g.Clear(Color.White); g.DrawImage(image, 0, 0, image.Width, image.Height); }
                return bitmap;
            }
        }
    }
    public static class BlogRules {
        public static string ExtractBlogId(string address, string fallback) {
            if(String.IsNullOrWhiteSpace(address))return fallback;
            Uri uri;if(!Uri.TryCreate(address.StartsWith("http")?address:"https://"+address,UriKind.Absolute,out uri))return fallback;
            if(!uri.Host.Equals("blog.naver.com",StringComparison.OrdinalIgnoreCase))return fallback;
            string path=uri.AbsolutePath.Trim('/');
            if(path.Equals("PostView.naver",StringComparison.OrdinalIgnoreCase)){
                var m=Regex.Match(uri.Query,@"(?:[?&])blogId=([A-Za-z0-9_-]+)",RegexOptions.IgnoreCase);
                if(m.Success)return m.Groups[1].Value;
                return fallback;
            }
            string first=path.Split('/')[0];
            if(String.IsNullOrEmpty(first)||first.Contains("."))return fallback;
            if(Regex.IsMatch(first,@"^(?:myblog|section|prologue|postwrite|feed|neighbor)$",RegexOptions.IgnoreCase))return fallback;
            return first;
        }
        public static string NewPostUrl(string blog) {
            return "https://blog.naver.com/"+blog.Trim('/')+"/postwrite";
        }
        public static bool HasStalePostQuery(string address) {
            if(String.IsNullOrWhiteSpace(address))return false;
            Uri uri;if(!Uri.TryCreate(address.StartsWith("http")?address:"https://"+address,UriKind.Absolute,out uri))return false;
            return Regex.IsMatch(uri.Query,@"(?:[?&])(logNo|categoryNo)=\d*",RegexOptions.IgnoreCase);
        }
        public static bool IsStoreAddress(string address) {
            if(String.IsNullOrWhiteSpace(address))return false;string s=Regex.Replace(address,@"\s+","");
            return s.Contains("인천")&&s.Contains("부평구")&&Regex.IsMatch(s,@"경원대로1367번길15(?![\d-])");
        }
        public static bool IsEditor(string address, string blog) {
            Uri uri; if (!Uri.TryCreate(address.StartsWith("http") ? address : "https://"+address, UriKind.Absolute,out uri)) return false;
            if (uri.Host != "blog.naver.com") return false;
            return uri.AbsolutePath.Equals("/"+blog+"/postwrite",StringComparison.OrdinalIgnoreCase)
                || (uri.AbsolutePath.TrimEnd('/').Equals("/"+blog,StringComparison.OrdinalIgnoreCase) && Regex.IsMatch(uri.Query,@"(?:[?&])Redirect=Write(?:&|$)", RegexOptions.IgnoreCase));
        }
        public static string PublishedUrl(string address, string blog) {
            Uri uri; if (!Uri.TryCreate(address.StartsWith("http") ? address : "https://"+address,UriKind.Absolute,out uri)) return null;
            if (uri.Host != "blog.naver.com") return null;
            var m=Regex.Match(uri.AbsolutePath,"^/"+Regex.Escape(blog)+@"/(\d+)/?$", RegexOptions.IgnoreCase);
            if (m.Success) return "https://blog.naver.com/"+blog+"/"+m.Groups[1].Value;
            if(uri.AbsolutePath.Equals("/PostView.naver",StringComparison.OrdinalIgnoreCase)){
                var query=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
                foreach(string pair in uri.Query.TrimStart('?').Split('&')){var parts=pair.Split(new[]{'='},2);if(parts.Length==2)query[WebUtility.UrlDecode(parts[0])]=WebUtility.UrlDecode(parts[1]);}
                string id,number;
                if(query.TryGetValue("blogId",out id)&&id.Equals(blog,StringComparison.OrdinalIgnoreCase)&&query.TryGetValue("logNo",out number)&&Regex.IsMatch(number,@"^\d+$"))return "https://blog.naver.com/"+blog+"/"+number;
            }
            return null;
        }
    }
    public static class PlaceRules {
        public static int ChooseIndex(string[] texts, bool[] matchesAddress) {
            return ChooseIndex(texts, matchesAddress, "모두컴카페", 2);
        }
        public static int ChooseIndex(string[] texts, bool[] matchesAddress, string preferredName, int preferredOrder1Based) {
            if (texts == null || matchesAddress == null || texts.Length != matchesAddress.Length || texts.Length == 0) return -1;
            string normPref = AutoRules.NormalizeForCompare(preferredName ?? "");
            if (normPref.Length > 0) {
                for (int i = 0; i < texts.Length; i++) {
                    string t = AutoRules.NormalizeForCompare(texts[i] ?? "");
                    if (t == normPref) return i;
                }
                for (int i = 0; i < texts.Length; i++) {
                    string t = AutoRules.NormalizeForCompare(texts[i] ?? "");
                    if (t.Contains(normPref)) return i;
                }
            }
            // Fallback to 1-based order among address matches if available, else all items.
            var addrIndices = new List<int>();
            for (int i = 0; i < matchesAddress.Length; i++) {
                if (matchesAddress[i]) addrIndices.Add(i);
            }
            int zeroBased = preferredOrder1Based - 1;
            if (addrIndices.Count > 0) {
                if (zeroBased >= 0 && zeroBased < addrIndices.Count) return addrIndices[zeroBased];
                return addrIndices[0];
            }
            if (zeroBased >= 0 && zeroBased < texts.Length) return zeroBased;
            return 0;
        }
    }
    public sealed class MacroSettings {
        public string MapAddress = "인천 부평구 경원대로1367번길 15";
        public string PlaceName = "모두컴카페";
        public int PlaceOrder = 2;
        public int BatchDelaySec = 60;
        public static MacroSettings Load(string path) {
            var s = new MacroSettings();
            try {
                if (!File.Exists(path)) return s;
                var doc = XDocument.Load(path);
                var r = doc.Root;
                if (r == null) return s;
                var addr = (string)r.Element("MapAddress");
                var name = (string)r.Element("PlaceName");
                var ord = (string)r.Element("PlaceOrder");
                var delay = (string)r.Element("BatchDelaySec");
                if (!String.IsNullOrWhiteSpace(addr)) s.MapAddress = addr.Trim();
                if (name != null) s.PlaceName = name.Trim();
                int n;
                if (Int32.TryParse(ord, out n) && n >= 1 && n <= 20) s.PlaceOrder = n;
                if (Int32.TryParse(delay, out n) && n >= 10 && n <= 600) s.BatchDelaySec = n;
            } catch {}
            return s;
        }
        public void Save(string path) {
            try {
                var doc = new XDocument(
                    new XElement("settings",
                        new XElement("MapAddress", MapAddress ?? ""),
                        new XElement("PlaceName", PlaceName ?? ""),
                        new XElement("PlaceOrder", PlaceOrder.ToString(CultureInfo.InvariantCulture)),
                        new XElement("BatchDelaySec", BatchDelaySec.ToString(CultureInfo.InvariantCulture))
                    )
                );
                doc.Save(path);
            } catch {}
        }
    }
    public static class AutoRules {
        public static string NormalizeForCompare(string text) {
            if (String.IsNullOrEmpty(text)) return "";
            var sb = new StringBuilder(text.Length);
            for (int i = 0; i < text.Length; i++) {
                char ch = text[i];
                if (ch == '\u200B' || ch == '\u200C' || ch == '\u200D' || ch == '\uFEFF' || ch == '\u00A0') continue;
                if (Char.IsWhiteSpace(ch) || ch == '|' || ch == '｜' || ch == '·' || ch == '•') continue;
                sb.Append(Char.ToLowerInvariant(ch));
            }
            return sb.ToString();
        }
        public static string FirstLinePrefix(string text, int maxLength) {
            if (String.IsNullOrWhiteSpace(text) || maxLength <= 0) return "";
            string[] lines = text.Split(new[]{'\r','\n'}, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++) {
                string line = lines[i].Trim();
                if (line.Length > 0) return line.Substring(0, Math.Min(line.Length, maxLength));
            }
            return "";
        }
        public static string FirstKey(string text, int maxNormalizedLength) {
            string norm = NormalizeForCompare(FirstLinePrefix(text, Math.Max(40, maxNormalizedLength * 2)));
            if (norm.Length == 0 || maxNormalizedLength <= 0) return "";
            return norm.Substring(0, Math.Min(norm.Length, maxNormalizedLength));
        }
        public static bool IsUniqueCandidate(int count) {
            return count == 1;
        }
    }
    public static class PublishLayout {
        // Indices refer to the original candidates. No fixed pixel cutoff or right-half assumption.
        public static int Choose(double[] tops,bool final,bool settingsVisible){
            if(tops.Length==0||tops.Length>2)return -1;
            if(tops.Length==1)return final?(settingsVisible?0:-1):(settingsVisible?-1:0);
            int upper=tops[0]<tops[1]?0:1,lower=1-upper;
            if(Math.Abs(tops[upper]-tops[lower])<6)return -1;
            return final?lower:upper;
        }
    }
    public sealed class History {
        readonly string path;
        readonly List<XElement> records = new List<XElement>();
        public History(string file) {
            path=file;
            if(File.Exists(path)) records.AddRange(XDocument.Load(path).Root.Elements("post").Select(x=>new XElement(x)));
        }
        public bool Contains(Post p) { return records.Any(x => (string)x.Attribute("sha256")==p.Hash); }
        public bool HasName(string name) { return records.Any(x => String.Equals((string)x.Attribute("file"),name,StringComparison.OrdinalIgnoreCase)); }
        public void Add(Post p, string url) {
            if(Contains(p)) return;
            records.Add(new XElement("post",new XAttribute("file",Path.GetFileName(p.FilePath)),new XAttribute("sha256",p.Hash),new XAttribute("title",p.Title),new XAttribute("url",url),new XAttribute("at",DateTimeOffset.Now.ToString("o"))));
            string tmp=path+".tmp";
            new XDocument(new XElement("published",records.Select(x=>new XElement(x)))).Save(tmp);
            if(File.Exists(path)) File.Replace(tmp,path,path+".bak"); else File.Move(tmp,path);
        }
    }
}