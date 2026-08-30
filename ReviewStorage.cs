using System;
using System.Collections.Generic;
using System.IO;
using System.Security;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace CHCReviewStudio
{
    public static class ReviewStorage
    {
        public static string LocalFolderOverride { get; set; }

        public static string LocalFolder
        {
            get
            {
                string path = String.IsNullOrWhiteSpace(LocalFolderOverride)
                    ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CHC Review Studio")
                    : LocalFolderOverride;
                Directory.CreateDirectory(path);
                return path;
            }
        }

        public static string LegacyAutoSavePath
        {
            get { return Path.Combine(LocalFolder, "autosave.chcreview"); }
        }

        public static string AutoSavePathFor(string reviewId)
        {
            string safeId = String.IsNullOrWhiteSpace(reviewId) ? "untitled" : reviewId;
            return Path.Combine(LocalFolder, "recovery-" + safeId + ".chcreview");
        }

        public static void Save(string path, ReviewState state)
        {
            Normalize(state);
            state.LastSavedUtc = DateTime.UtcNow.ToString("o");
            AtomicWrite(path, Serialize(state), true);
            try { RememberRecent(path); } catch { /* Recent history must never make a successful review save fail. */ }
        }

        public static void SaveRecovery(ReviewState state)
        {
            Normalize(state);
            state.LastRecoveryUtc = DateTime.UtcNow.ToString("o");
            AtomicWrite(AutoSavePathFor(state.Id), Serialize(state), false);
        }

        public static ReviewState Load(string path)
        {
            string json = File.ReadAllText(path, Encoding.UTF8);
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = Int32.MaxValue;
            ReviewState state = serializer.Deserialize<ReviewState>(json);
            if (state == null) throw new InvalidDataException("The review file did not contain a valid review.");
            Normalize(state);
            try { RememberRecent(path); } catch { /* The review itself is valid even when recent history is unavailable. */ }
            return state;
        }

        public static void Normalize(ReviewState state)
        {
            if (state.SchemaVersion < 1) state.SchemaVersion = 1;
            if (state.Answers == null) state.Answers = new Dictionary<string, CriterionAnswer>();
            if (state.Caps == null) state.Caps = new Dictionary<string, bool>();
            if (state.Comments == null) state.Comments = new List<CommentEntry>();
            if (String.IsNullOrWhiteSpace(state.ReviewType)) state.ReviewType = "Entry";
            if (String.IsNullOrWhiteSpace(state.Id)) state.Id = Guid.NewGuid().ToString("N");
            if (String.IsNullOrWhiteSpace(state.ReviewDate)) state.ReviewDate = DateTime.Today.ToString("yyyy-MM-dd");
            if (state.Title == null) state.Title = "";
            if (state.Author == null) state.Author = "";
            if (state.Reviewer == null) state.Reviewer = "";
            if (state.ReviewStatus == null) state.ReviewStatus = "Official submission";
            if (state.IntendedEffect == null) state.IntendedEffect = "";
            if (state.SourcePath == null) state.SourcePath = "";
            if (state.SourceHash == null) state.SourceHash = "";
            if (state.SourceLastModifiedUtc == null) state.SourceLastModifiedUtc = "";
            if (state.BestElements == null) state.BestElements = "";
            if (state.HighestPriorityRevisions == null) state.HighestPriorityRevisions = "";
            if (state.NextMilestone == null) state.NextMilestone = "";
            if (state.OverallNote == null) state.OverallNote = "";
            if (state.LastRecoveryUtc == null) state.LastRecoveryUtc = "";
            foreach (CommentEntry comment in state.Comments)
            {
                if (comment == null) continue;
                if (String.IsNullOrWhiteSpace(comment.Id)) comment.Id = Guid.NewGuid().ToString("N");
                if (comment.SourceLocation == null) comment.SourceLocation = "";
                if (comment.Status == null) comment.Status = "Open";
                if (comment.RelatedCriterionKey == null) comment.RelatedCriterionKey = "";
                if (comment.CanonClassification == null) comment.CanonClassification = "Reasonable inference";
                if (comment.CanonReference == null) comment.CanonReference = "";
                if (comment.Severity == null) comment.Severity = "Moderate";
                if (comment.ActivatedCapKey == null) comment.ActivatedCapKey = "";
            }
            state.SchemaVersion = 2;
        }

        public static string ComputeFileHash(string path)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream stream = File.OpenRead(path))
            {
                byte[] hash = sha.ComputeHash(stream);
                StringBuilder value = new StringBuilder(hash.Length * 2);
                foreach (byte item in hash) value.Append(item.ToString("x2"));
                return value.ToString();
            }
        }

        public static void CaptureSourceFingerprint(ReviewState state)
        {
            if (state == null || String.IsNullOrWhiteSpace(state.SourcePath) || !File.Exists(state.SourcePath)) return;
            state.SourceHash = ComputeFileHash(state.SourcePath);
            state.SourceLastModifiedUtc = File.GetLastWriteTimeUtc(state.SourcePath).ToString("o");
        }

        public static bool SourceHasChanged(ReviewState state)
        {
            if (state == null || String.IsNullOrWhiteSpace(state.SourcePath) || !File.Exists(state.SourcePath) || String.IsNullOrWhiteSpace(state.SourceHash)) return false;
            return !String.Equals(state.SourceHash, ComputeFileHash(state.SourcePath), StringComparison.OrdinalIgnoreCase);
        }

        public static List<string> GetRecentFiles()
        {
            List<string> result = new List<string>();
            string path = Path.Combine(LocalFolder, "recent.txt");
            if (!File.Exists(path)) return result;
            foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
            {
                if (!String.IsNullOrWhiteSpace(line) && File.Exists(line) && !IsRecoveryPath(line) && !result.Contains(line)) result.Add(line);
                if (result.Count == 12) break;
            }
            return result;
        }

        public static void RememberRecent(string reviewPath)
        {
            if (String.IsNullOrWhiteSpace(reviewPath) || !File.Exists(reviewPath) || IsRecoveryPath(reviewPath)) return;
            List<string> paths = GetRecentFiles();
            paths.RemoveAll(delegate(string item) { return String.Equals(item, reviewPath, StringComparison.OrdinalIgnoreCase); });
            paths.Insert(0, reviewPath);
            if (paths.Count > 12) paths.RemoveRange(12, paths.Count - 12);
            AtomicWrite(Path.Combine(LocalFolder, "recent.txt"), String.Join(Environment.NewLine, paths.ToArray()), false);
        }

        public static bool IsRecoveryPath(string path)
        {
            if (String.IsNullOrWhiteSpace(path)) return false;
            string name = Path.GetFileName(path);
            return name.StartsWith("recovery-", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".chcreview", StringComparison.OrdinalIgnoreCase);
        }

        public static List<string> GetRecoveryFiles()
        {
            return new List<string>(Directory.GetFiles(LocalFolder, "recovery-*.chcreview"));
        }

        public static void DeleteRecovery(ReviewState state)
        {
            if (state == null) return;
            string path = AutoSavePathFor(state.Id);
            if (File.Exists(path)) File.Delete(path);
        }

        private static string Serialize(ReviewState state)
        {
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = Int32.MaxValue;
            return serializer.Serialize(state);
        }

        private static void AtomicWrite(string path, string content, bool keepBackup)
        {
            string fullPath = Path.GetFullPath(path);
            string folder = Path.GetDirectoryName(fullPath);
            if (!String.IsNullOrWhiteSpace(folder)) Directory.CreateDirectory(folder);
            string temporary = fullPath + ".tmp-" + Guid.NewGuid().ToString("N");
            try
            {
                File.WriteAllText(temporary, content, new UTF8Encoding(true));
                if (File.Exists(fullPath))
                {
                    string backup = keepBackup ? fullPath + ".bak" : null;
                    File.Replace(temporary, fullPath, backup, true);
                }
                else
                {
                    File.Move(temporary, fullPath);
                }
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }

        public static string BuildClipboardSummary(ReviewState state, RubricDefinition rubric, ScoreResult result)
        {
            StringBuilder b = new StringBuilder();
            b.AppendLine("CHC REVIEW SUMMARY");
            b.AppendLine("==================");
            b.AppendLine("Title: " + Safe(state.Title, "Untitled"));
            b.AppendLine("Type: " + rubric.DisplayName);
            b.AppendLine("Author: " + Safe(state.Author, "Not provided"));
            b.AppendLine("Reviewer: " + Safe(state.Reviewer, "Not provided"));
            b.AppendLine("Score: " + (result.Complete ? result.RawTotal.ToString("0.0") + "/100" : "Incomplete — " + result.RatedCriteria + "/" + result.TotalCriteria + " rated"));
            b.AppendLine("Average criterion rating: " + result.AverageRating.ToString("0.00") + "/4");
            b.AppendLine("Tier: " + result.FinalTier);
            b.AppendLine("Verdict: " + result.Verdict);
            b.AppendLine();
            b.AppendLine("CATEGORY SCORES");
            foreach (CategoryScore category in result.Categories)
            {
                b.AppendLine("- " + category.Definition.Name + ": " + category.Score.ToString("0.0") + "/" + category.Definition.Weight);
            }
            if (result.AppliedRules.Count > 0)
            {
                b.AppendLine();
                b.AppendLine("APPLIED SAFEGUARDS / CAPS");
                foreach (string rule in result.AppliedRules) b.AppendLine("- " + rule);
            }
            if (!String.IsNullOrWhiteSpace(state.BestElements))
            {
                b.AppendLine();
                b.AppendLine("BEST ELEMENTS");
                b.AppendLine(state.BestElements.Trim());
            }
            if (!String.IsNullOrWhiteSpace(state.HighestPriorityRevisions))
            {
                b.AppendLine();
                b.AppendLine("HIGHEST-PRIORITY REVISIONS");
                b.AppendLine(state.HighestPriorityRevisions.Trim());
            }
            if (!String.IsNullOrWhiteSpace(state.NextMilestone))
            {
                b.AppendLine();
                b.AppendLine("NEXT MILESTONE");
                b.AppendLine(state.NextMilestone.Trim());
            }
            return b.ToString();
        }

        public static void ExportCommentsCsv(string path, IList<CommentEntry> comments)
        {
            StringBuilder b = new StringBuilder();
            b.AppendLine("Finding ID,Exact selection,Source location,Type,Priority,Reviewer direction,Mechanical correction only,Status,Related criterion,Canon classification,Canon reference,Severity,Activated cap");
            foreach (CommentEntry comment in comments)
            {
                if (IsEmptyComment(comment)) continue;
                b.Append(Csv(comment.Id)).Append(",");
                b.Append(Csv(comment.ExactSelection)).Append(",");
                b.Append(Csv(comment.SourceLocation)).Append(",");
                b.Append(Csv(comment.Type)).Append(",");
                b.Append(Csv(comment.Priority)).Append(",");
                b.Append(Csv(comment.ReviewerDirection)).Append(",");
                b.Append(Csv(comment.MechanicalCorrection)).Append(",");
                b.Append(Csv(comment.Status)).Append(",");
                b.Append(Csv(comment.RelatedCriterionKey)).Append(",");
                b.Append(Csv(comment.CanonClassification)).Append(",");
                b.Append(Csv(comment.CanonReference)).Append(",");
                b.Append(Csv(comment.Severity)).Append(",");
                b.AppendLine(Csv(comment.ActivatedCapKey));
            }
            File.WriteAllText(path, b.ToString(), new UTF8Encoding(true));
        }

        public static void ExportHtml(string path, ReviewState state, RubricDefinition rubric, ScoreResult result)
        {
            StringBuilder b = new StringBuilder();
            b.AppendLine("<!doctype html><html><head><meta charset=\"utf-8\"><title>CHC Review Report</title>");
            b.AppendLine("<style>@page{margin:18mm 16mm}*{box-sizing:border-box}body{font-family:'Segoe UI',Arial,sans-serif;color:#17232b;background:#eef1f0;margin:0;line-height:1.45}main{max-width:1060px;margin:30px auto;background:#fcfbf7;padding:48px 56px;border-top:8px solid #142a33}h1{color:#142a33;margin:0;font-size:36px;letter-spacing:-.5px}h2{color:#142a33;border-bottom:1px solid #d7dedf;padding-bottom:8px;margin-top:38px}h3{color:#142a33;margin:24px 0 7px}.kicker{color:#8f461f;font-size:12px;font-weight:800;letter-spacing:1.3px;text-transform:uppercase}.meta{display:grid;grid-template-columns:1fr 1fr;gap:8px 34px;margin:25px 0}.decision{display:grid;grid-template-columns:145px 1fr;border-top:2px solid #142a33;border-bottom:1px solid #d7dedf;padding:20px 0;margin:28px 0}.tier{font-size:40px;font-weight:800;color:#8f461f}.muted{color:#5b6870}.badge{display:inline-block;padding:2px 7px;border:1px solid #d7dedf;font-size:11px;font-weight:700}.toc{columns:2;border-left:3px solid #8f461f;padding:8px 18px;margin:28px 0}.toc a{display:block;color:#142a33;text-decoration:none;margin:5px 0}table{border-collapse:collapse;width:100%;margin:13px 0 22px;break-inside:auto}thead{display:table-header-group}tr{break-inside:avoid}th{background:#142a33;color:white;text-align:left}th,td{border:1px solid #d7dedf;padding:8px;vertical-align:top}.rating{font-weight:800;text-align:center}.warning{background:#fff8ed;border-left:4px solid #8a5b16;padding:10px 14px;margin:8px 0}.blocked{border-left-color:#a23d3d}.ok{border-left:4px solid #346b52;padding:8px 12px;margin:6px 0}.note{white-space:pre-wrap}.finding{border-bottom:1px solid #d7dedf;padding:14px 0;break-inside:avoid}.finding-id{font-family:Consolas,monospace;color:#8f461f;font-size:12px}.footer{margin-top:44px;padding-top:14px;border-top:1px solid #d7dedf;color:#5b6870;font-size:12px}@media print{body{background:white}main{margin:0;max-width:none;padding:0;border-top-width:5px}h2{break-after:avoid}.page-break{break-before:page}}</style></head><body><main>");
            b.Append("<div class=\"kicker\">Cubic Hauntings Committee · Editorial review</div><h1>").Append(H(Safe(state.Title, "Untitled review"))).Append("</h1><p class=\"muted\">").Append(H(rubric.DisplayName)).Append(" · ").Append(H(state.ReviewStatus)).Append("</p>");
            b.Append("<div class=\"meta\"><div><strong>Title:</strong> ").Append(H(state.Title)).Append("</div>");
            b.Append("<div><strong>Material:</strong> ").Append(H(rubric.DisplayName)).Append("</div>");
            b.Append("<div><strong>Author:</strong> ").Append(H(state.Author)).Append("</div>");
            b.Append("<div><strong>Reviewer:</strong> ").Append(H(state.Reviewer)).Append("</div>");
            b.Append("<div><strong>Review date:</strong> ").Append(H(state.ReviewDate)).Append("</div>");
            b.Append("<div><strong>Status:</strong> ").Append(H(state.ReviewStatus)).Append("</div></div>");
            if (!String.IsNullOrWhiteSpace(state.IntendedEffect))
                b.Append("<p><strong>Intended effect:</strong> ").Append(H(state.IntendedEffect)).Append("</p>");
            b.Append("<div class=\"decision\"><div class=\"tier\">").Append(H(result.Complete ? result.FinalTier : "DRAFT")).Append("</div><div><strong>");
            b.Append(result.Complete ? result.RawTotal.ToString("0.0") + "/100" : result.RatedCriteria + "/" + result.TotalCriteria + " criteria rated");
            b.Append("</strong><br><span class=\"muted\">");
            if (result.Complete) b.Append("Average rating ").Append(result.AverageRating.ToString("0.00")).Append("/4 · complete");
            else b.Append("No tier is assigned until every criterion is rated.");
            b.Append("</span><br>").Append(H(result.Verdict)).Append("</div></div>");

            b.Append("<nav class=\"toc\"><strong>Report contents</strong><a href=\"#decision\">Decision and safeguards</a><a href=\"#categories\">Category results</a><a href=\"#scoring\">Detailed scoring</a><a href=\"#summary\">Reviewer summary</a><a href=\"#findings\">Findings</a><a href=\"#checks\">Completion checks</a></nav>");

            b.Append("<section id=\"decision\"><h2>Decision and safeguards</h2>");
            if (result.AppliedRules.Count > 0)
            {
                foreach (string rule in result.AppliedRules) b.Append("<div class=\"warning\">").Append(H(rule)).Append("</div>");
            }
            else b.Append("<div class=\"ok\">No scoring safeguard or tier cap currently changes the result.</div>");
            b.Append("</section>");

            b.Append("<section id=\"categories\"><h2>Category results</h2><table><thead><tr><th>#</th><th>Category</th><th>Progress</th><th>Weighted score</th></tr></thead><tbody>");
            foreach (CategoryScore category in result.Categories)
            {
                b.Append("<tr><td>").Append(category.Definition.Number).Append("</td><td>").Append(H(category.Definition.Name));
                b.Append("</td><td>").Append(category.RatedCount).Append("/").Append(category.CriterionCount);
                b.Append("</td><td><strong>").Append(category.Score.ToString("0.0")).Append("/").Append(category.Definition.Weight).Append("</strong></td></tr>");
            }
            b.Append("</tbody></table></section>");

            b.Append("<section id=\"scoring\" class=\"page-break\"><h2>Detailed scoring</h2>");
            foreach (CategoryDefinition category in rubric.Categories)
            {
                b.Append("<h3>").Append(category.Number).Append(". ").Append(H(category.Name)).Append(" <span class=\"badge\">");
                b.Append(category.Weight).Append(" points</span></h3><p class=\"muted\">").Append(H(category.Description)).Append("</p>");
                b.Append("<table><thead><tr><th>Criterion</th><th>Reviewer question</th><th>Rating</th><th>Evidence / note</th></tr></thead><tbody>");
                foreach (CriterionDefinition criterion in category.Criteria)
                {
                    CriterionAnswer answer = ScoringEngine.GetAnswer(state, rubric, category, criterion);
                    b.Append("<tr><td>").Append(H(criterion.Name)).Append("</td><td>").Append(H(criterion.Question)).Append("</td><td class=\"rating\">");
                    b.Append(answer.Rating < 0 ? "—" : answer.Rating.ToString() + "/4").Append("</td><td class=\"note\">").Append(H(answer.Evidence)).Append("</td></tr>");
                }
                b.Append("</tbody></table>");
            }
            b.Append("</section>");

            b.Append("<section id=\"summary\" class=\"page-break\"><h2>Reviewer summary</h2>");
            AddNote(b, "Overall assessment", state.OverallNote);
            AddNote(b, "Best elements to preserve", state.BestElements);
            AddNote(b, "Highest-priority revisions", state.HighestPriorityRevisions);
            AddNote(b, "Next milestone", state.NextMilestone);
            if (String.IsNullOrWhiteSpace(state.OverallNote) && String.IsNullOrWhiteSpace(state.BestElements) && String.IsNullOrWhiteSpace(state.HighestPriorityRevisions) && String.IsNullOrWhiteSpace(state.NextMilestone))
                b.Append("<p class=\"muted\">The reviewer summary has not been completed.</p>");
            b.Append("</section>");

            b.Append("<section id=\"findings\"><h2>Findings and Google Docs guidance</h2>");
            int commentCount = 0;
            foreach (CommentEntry comment in state.Comments)
            {
                if (IsEmptyComment(comment)) continue;
                commentCount++;
                b.Append("<article class=\"finding\"><div class=\"finding-id\">FND-").Append(H(comment.Id == null ? "" : comment.Id.Substring(0, Math.Min(7, comment.Id.Length)).ToUpperInvariant())).Append(" · ").Append(H(comment.Type)).Append(" · ").Append(H(comment.Priority)).Append(" · ").Append(H(comment.Status)).Append("</div>");
                b.Append("<h3>Exact selection</h3><div class=\"note\">“").Append(H(comment.ExactSelection)).Append("”</div>");
                if (!String.IsNullOrWhiteSpace(comment.SourceLocation)) b.Append("<p class=\"muted\">").Append(H(comment.SourceLocation)).Append("</p>");
                if (!String.IsNullOrWhiteSpace(comment.ReviewerDirection)) b.Append("<h3>Reviewer direction</h3><div class=\"note\">").Append(H(comment.ReviewerDirection)).Append("</div>");
                if (!String.IsNullOrWhiteSpace(comment.MechanicalCorrection)) b.Append("<h3>Mechanical correction only</h3><div class=\"note\">").Append(H(comment.MechanicalCorrection)).Append("</div>");
                if (comment.Type == "Canon")
                {
                    b.Append("<h3>Canon assessment</h3><p>").Append(H(comment.CanonClassification)).Append(" · ").Append(H(comment.Severity));
                    if (!String.IsNullOrWhiteSpace(comment.CanonReference)) b.Append(" · Reference: ").Append(H(comment.CanonReference));
                    b.Append("</p>");
                }
                b.Append("</article>");
            }
            if (commentCount == 0) b.Append("<p class=\"muted\">No findings recorded.</p>");
            b.Append("</section>");

            b.Append("<section id=\"checks\"><h2>Completion checks</h2>");
            if (!result.Complete) b.Append("<div class=\"warning blocked\">").Append(result.TotalCriteria - result.RatedCriteria).Append(" criteria remain unrated.</div>");
            if (result.EvidenceWarnings.Count > 0)
            {
                foreach (string warning in result.EvidenceWarnings) b.Append("<div class=\"warning\">").Append(H(warning)).Append("</div>");
            }
            if (result.Complete && result.EvidenceWarnings.Count == 0) b.Append("<div class=\"ok\">All criteria are rated and required evidence notes are present.</div>");
            b.Append("</section>");
            b.Append("<p class=\"footer\">Generated locally by CHC Review Studio. The reviewer identified and graded issues; substantive authorship remains with the writer.</p>");
            b.Append("</main></body></html>");
            File.WriteAllText(path, b.ToString(), new UTF8Encoding(true));
        }

        private static void AddNote(StringBuilder b, string label, string value)
        {
            if (String.IsNullOrWhiteSpace(value)) return;
            b.Append("<h3>").Append(H(label)).Append("</h3><div class=\"note\">").Append(H(value)).Append("</div>");
        }

        private static bool IsEmptyComment(CommentEntry comment)
        {
            return comment == null || (String.IsNullOrWhiteSpace(comment.ExactSelection) &&
                String.IsNullOrWhiteSpace(comment.ReviewerDirection) && String.IsNullOrWhiteSpace(comment.MechanicalCorrection));
        }

        private static string Safe(string value, string fallback)
        {
            return String.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
        }

        private static string H(string value)
        {
            if (String.IsNullOrEmpty(value)) return "";
            return SecurityElement.Escape(value) ?? "";
        }

        private static string Csv(string value)
        {
            if (value == null) value = "";
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }
    }
}
