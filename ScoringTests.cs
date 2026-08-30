using System;
using System.IO;
using System.IO.Packaging;
using System.Text;

namespace CHCReviewStudio
{
    internal static class ScoringTests
    {
        private static int failures;

        private static void Assert(bool condition, string name)
        {
            if (condition) Console.WriteLine("PASS  " + name);
            else { Console.WriteLine("FAIL  " + name); failures++; }
        }

        private static void RateAll(ReviewState state, RubricDefinition rubric, int rating)
        {
            foreach (CategoryDefinition category in rubric.Categories)
                foreach (CriterionDefinition criterion in category.Criteria)
                    ScoringEngine.GetAnswer(state, rubric, category, criterion).Rating = rating;
        }

        public static int Main()
        {
            foreach (string type in new string[] { "Entry", "Story", "Group of Interest" })
            {
                RubricDefinition rubric = RubricData.Get(type);
                int totalWeight = 0;
                foreach (CategoryDefinition category in rubric.Categories) totalWeight += category.Weight;
                Assert(totalWeight == 100, type + " weights total 100");
            }

            RubricDefinition entry = RubricData.Get("Entry");
            ReviewState perfect = new ReviewState();
            RateAll(perfect, entry, 4);
            ScoreResult perfectResult = ScoringEngine.Calculate(perfect, entry);
            Assert(perfectResult.Complete, "Perfect review is complete");
            Assert(perfectResult.RawTotal == 100.0, "Perfect review scores 100");
            Assert(perfectResult.FinalTier == "S", "Perfect review receives S");

            ReviewState strong = new ReviewState();
            RateAll(strong, entry, 3);
            ScoreResult strongResult = ScoringEngine.Calculate(strong, entry);
            Assert(strongResult.RawTotal == 75.0, "All 3 ratings score 75");
            Assert(strongResult.FinalTier == "C", "75 points receives C");

            ReviewState partial = new ReviewState();
            ScoringEngine.GetAnswer(partial, entry, entry.Categories[0], entry.Categories[0].Criteria[0]).Rating = 4;
            Assert(ScoringEngine.Calculate(partial, entry).FinalTier == "INCOMPLETE", "Partial review stays incomplete");

            ReviewState cap = new ReviewState();
            RateAll(cap, entry, 4);
            cap.Caps["direct_duplicate"] = true;
            Assert(ScoringEngine.Calculate(cap, entry).FinalTier == "D", "Direct duplicate caps at D");
            cap.Caps["ai_final_prose"] = true;
            Assert(ScoringEngine.Calculate(cap, entry).FinalTier == "NOT ELIGIBLE", "AI final prose is not eligible");

            ReviewState safeguard = new ReviewState();
            RateAll(safeguard, entry, 4);
            ScoringEngine.GetAnswer(safeguard, entry, entry.Categories[0], entry.Categories[0].Criteria[0]).Rating = 1;
            Assert(ScoringEngine.Calculate(safeguard, entry).FinalTier == "A", "S safeguard lowers a low essential criterion to A");

            ReviewState categoryFloor = new ReviewState();
            RateAll(categoryFloor, entry, 4);
            CategoryDefinition last = entry.Categories[entry.Categories.Count - 1];
            foreach (CriterionDefinition criterion in last.Criteria)
                ScoringEngine.GetAnswer(categoryFloor, entry, last, criterion).Rating = 2;
            Assert(ScoringEngine.Calculate(categoryFloor, entry).FinalTier == "B", "A category floor safeguard lowers to B");

            Assert(ScoringEngine.TierForScore(95) == "S", "S lower boundary");
            Assert(ScoringEngine.TierForScore(94) == "A", "A upper boundary");
            Assert(ScoringEngine.TierForScore(40) == "E", "E lower boundary");
            Assert(ScoringEngine.TierForScore(39) == "F", "F upper boundary");

            string tempFolder = Path.Combine(Path.GetTempPath(), "CHCReviewStudioTests");
            Directory.CreateDirectory(tempFolder);
            ReviewStorage.LocalFolderOverride = tempFolder;
            string reviewPath = Path.Combine(tempFolder, "roundtrip.chcreview");
            string reportPath = Path.Combine(tempFolder, "report.html");
            perfect.Title = "Test Entry";
            ReviewStorage.Save(reviewPath, perfect);
            perfect.Title = "Updated Test Entry";
            ReviewStorage.Save(reviewPath, perfect);
            Assert(File.Exists(reviewPath + ".bak"), "Atomic save keeps a backup");
            ReviewState loaded = ReviewStorage.Load(reviewPath);
            Assert(loaded.Title == "Updated Test Entry" && loaded.Answers.Count == perfect.Answers.Count, "Review save/load round trip");
            loaded.SchemaVersion = 1;
            loaded.Comments.Add(new CommentEntry { Id = null, Status = null, SourceLocation = null });
            ReviewStorage.Normalize(loaded);
            Assert(loaded.SchemaVersion == 2 && !String.IsNullOrWhiteSpace(loaded.Comments[0].Id), "Schema migration supplies stable finding IDs");
            ReviewState second = new ReviewState();
            ReviewStorage.SaveRecovery(loaded);
            ReviewStorage.SaveRecovery(second);
            Assert(ReviewStorage.AutoSavePathFor(loaded.Id) != ReviewStorage.AutoSavePathFor(second.Id), "Recovery is stored per review ID");
            Assert(File.Exists(ReviewStorage.AutoSavePathFor(loaded.Id)), "Recovery copy is written");
            ReviewStorage.ExportHtml(reportPath, loaded, entry, ScoringEngine.Calculate(loaded, entry));
            Assert(File.Exists(reportPath) && File.ReadAllText(reportPath).Contains("Updated Test Entry"), "HTML report export");

            string docxPath = Path.Combine(tempFolder, "source-reader.docx");
            using (Package package = Package.Open(docxPath, FileMode.Create, FileAccess.ReadWrite))
            {
                PackagePart part = package.CreatePart(new Uri("/word/document.xml", UriKind.Relative), "application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml");
                string xml = "<?xml version=\"1.0\"?><w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body><w:p><w:pPr><w:pStyle w:val=\"Heading1\"/></w:pPr><w:r><w:t>Discovery</w:t></w:r></w:p><w:p><w:r><w:t>Pērkontēvs appeared near a cliff.</w:t></w:r></w:p></w:body></w:document>";
                using (Stream stream = part.GetStream(FileMode.Create, FileAccess.Write))
                using (StreamWriter writer = new StreamWriter(stream, new UTF8Encoding(false))) writer.Write(xml);
            }
            SourceDocument source = SourceDocument.Load(docxPath);
            Assert(source.Paragraphs.Count == 2 && source.Paragraphs[0].IsHeading, "DOCX source reader extracts headings and paragraphs");
            Assert(source.FindLocation("near a cliff") == "Paragraph 2", "Source excerpts resolve to paragraph locations");
            string suppliedSource = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "granduncle.docx");
            if (File.Exists(suppliedSource))
            {
                SourceDocument supplied = SourceDocument.Load(suppliedSource);
                Assert(supplied.Paragraphs.Count > 0, "Supplied granduncle.docx renders in the integrated reader");
            }

            Console.WriteLine();
            Console.WriteLine(failures == 0 ? "ALL TESTS PASSED" : failures + " TEST(S) FAILED");
            return failures == 0 ? 0 : 1;
        }
    }
}
