using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace CHCReviewStudio
{
    public partial class MainWindow : Window
    {
        private ReviewState state;
        private RubricDefinition rubric;
        private string currentPath;
        private string currentView = "Document";
        private SourceDocument sourceDocument;
        private readonly List<Run> sourceRuns = new List<Run>();
        private int sourceSearchIndex = -1;
        private CategoryDefinition selectedCategory;
        private CriterionDefinition selectedCriterion;
        private CommentEntry selectedFinding;
        private CommentEntry deletedFinding;
        private int deletedFindingIndex = -1;
        private bool loadingUi;
        private bool findingLoading;
        private bool dirty;
        private bool recoverySaved;
        private bool leftCollapsed;
        private string lastProblemDetails = "";
        private Action problemRetry;
        private readonly DispatcherTimer recoveryTimer;

        public MainWindow()
        {
            InitializeComponent();
            recoveryTimer = new DispatcherTimer();
            recoveryTimer.Interval = TimeSpan.FromSeconds(2.5);
            recoveryTimer.Tick += RecoveryTimer_Tick;
            PopulateCapChoices();
            RestorePaneWidths();
            LoadLibrary();
        }

        private void LoadLibrary()
        {
            List<RecentReviewItem> items = new List<RecentReviewItem>();
            foreach (string path in ReviewStorage.GetRecentFiles())
            {
                try
                {
                    ReviewState recent = ReviewStorage.Load(path);
                    RubricDefinition recentRubric = RubricData.Get(recent.ReviewType);
                    ScoreResult score = ScoringEngine.Calculate(recent, recentRubric);
                    items.Add(new RecentReviewItem
                    {
                        Path = path,
                        Title = String.IsNullOrWhiteSpace(recent.Title) ? Path.GetFileNameWithoutExtension(path) : recent.Title,
                        Details = recentRubric.DisplayName + " · " + recent.ReviewStatus + " · modified " + File.GetLastWriteTime(path).ToString("g"),
                        Progress = score.Complete ? score.FinalTier + " · " + score.RawTotal.ToString("0.0") : score.RatedCriteria + "/" + score.TotalCriteria + " rated"
                    });
                }
                catch { }
            }

            foreach (string recovery in ReviewStorage.GetRecoveryFiles())
            {
                try
                {
                    ReviewState recovered = ReviewStorage.Load(recovery);
                    if (items.Any(delegate(RecentReviewItem item) { return String.Equals(item.Path, recovery, StringComparison.OrdinalIgnoreCase); })) continue;
                    RubricDefinition rr = RubricData.Get(recovered.ReviewType);
                    ScoreResult score = ScoringEngine.Calculate(recovered, rr);
                    items.Insert(0, new RecentReviewItem
                    {
                        Path = recovery,
                        IsRecovery = true,
                        Title = "Recovery — " + (String.IsNullOrWhiteSpace(recovered.Title) ? "Untitled review" : recovered.Title),
                        Details = rr.DisplayName + " · recovered " + File.GetLastWriteTime(recovery).ToString("g"),
                        Progress = score.RatedCriteria + "/" + score.TotalCriteria + " rated"
                    });
                }
                catch { }
            }

            RecentReviewsList.ItemsSource = items;
            if (items.Count == 0)
            {
                RecentReviewsList.ItemsSource = new[] { new RecentReviewItem { Title = "No reviews yet", Details = "Create a review or open an existing .chcreview file.", Path = "", Progress = "" } };
            }
            LibraryOverlay.Visibility = Visibility.Visible;
        }

        private void StartReview(ReviewState newState, string path, bool fromRecovery)
        {
            loadingUi = true;
            state = newState;
            ReviewStorage.Normalize(state);
            rubric = RubricData.Get(state.ReviewType);
            currentPath = fromRecovery ? null : path;
            dirty = false;
            recoverySaved = fromRecovery;
            selectedCategory = rubric.Categories.Count == 0 ? null : rubric.Categories[0];
            selectedCriterion = selectedCategory == null || selectedCategory.Criteria.Count == 0 ? null : selectedCategory.Criteria[0];
            selectedFinding = null;
            deletedFinding = null;
            LoadPropertiesFromState();
            LoadSummaryFromState();
            LoadSourceDocument();
            loadingUi = false;
            LibraryOverlay.Visibility = Visibility.Collapsed;
            ShowPage("Document");
            RefreshAll();
            SetSaveLabel(fromRecovery ? "Recovered locally — save to keep this review" : "Opened " + DateTime.Now.ToString("t"));
        }

        private void NewReview_Click(object sender, RoutedEventArgs e)
        {
            NewReviewWindow dialog = new NewReviewWindow();
            dialog.Owner = this;
            if (dialog.ShowDialog() == true && dialog.ResultState != null) StartReview(dialog.ResultState, null, false);
        }

        private void OpenReview_Click(object sender, RoutedEventArgs e)
        {
            OpenFileDialog dialog = new OpenFileDialog();
            dialog.Title = "Open CHC review";
            dialog.Filter = "CHC review|*.chcreview|All files|*.*";
            if (dialog.ShowDialog(this) == true) OpenReviewPath(dialog.FileName, false);
        }

        private void OpenReviewPath(string path, bool recovery)
        {
            try { StartReview(ReviewStorage.Load(path), path, recovery); }
            catch (Exception ex) { ShowProblem("The review could not be opened.", ex, delegate { OpenReviewPath(path, recovery); }); }
        }

        private void RecentReviewsList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            RecentReviewItem item = RecentReviewsList.SelectedItem as RecentReviewItem;
            if (item != null && !String.IsNullOrWhiteSpace(item.Path)) OpenReviewPath(item.Path, item.IsRecovery);
        }

        private void RecentOpen_Click(object sender, RoutedEventArgs e)
        {
            Button button = sender as Button;
            RecentReviewItem item = button == null ? null : button.Tag as RecentReviewItem;
            if (item != null && !String.IsNullOrWhiteSpace(item.Path)) OpenReviewPath(item.Path, item.IsRecovery);
        }

        private void RefreshAll()
        {
            if (state == null || rubric == null) return;
            ScoreResult score = ScoringEngine.Calculate(state, rubric);
            TitleText.Text = String.IsNullOrWhiteSpace(state.Title) ? "Untitled review" : state.Title;
            Title = TitleText.Text + " — CHC Review Studio";
            RubricCountText.Text = score.RatedCriteria + "/" + score.TotalCriteria;
            FindingsCountText.Text = state.Comments.Count.ToString();
            DocumentStateText.Text = String.IsNullOrWhiteSpace(state.SourcePath) ? "No source" : (File.Exists(state.SourcePath) ? "Connected" : "Missing");
            DecisionStateText.Text = score.Complete ? score.FinalTier : "Draft";
            UpdateTopScore(score);
            RefreshCategoryQueue();
            RefreshCriteriaList();
            RefreshFindingsList();
            RefreshCapsPanel();
            RefreshCompletion(score);
            RefreshSelectionInspector();
        }

        private void UpdateTopScore(ScoreResult score)
        {
            if (score.RatedCriteria == 0)
            {
                TopScoreText.Text = "Unscored";
                TopProgressText.Text = "0 of " + score.TotalCriteria + " rated";
            }
            else if (!score.Complete)
            {
                double completion = score.TotalCriteria == 0 ? 0 : (double)score.RatedCriteria / score.TotalCriteria;
                if (completion < .25) TopScoreText.Text = "Unscored";
                else TopScoreText.Text = "Provisional " + Math.Round(score.AverageRating / 4.0 * 100.0).ToString("0") + "/100";
                TopProgressText.Text = score.RatedCriteria + " of " + score.TotalCriteria + " rated";
            }
            else
            {
                TopScoreText.Text = score.FinalTier + " · " + score.RawTotal.ToString("0.0") + "/100";
                TopProgressText.Text = "All " + score.TotalCriteria + " criteria rated";
            }
        }

        private void ShowPage(string page)
        {
            if (state == null) return;
            currentView = page;
            DocumentPage.Visibility = page == "Document" ? Visibility.Visible : Visibility.Collapsed;
            RubricPage.Visibility = page == "Rubric" ? Visibility.Visible : Visibility.Collapsed;
            FindingsPage.Visibility = page == "Findings" ? Visibility.Visible : Visibility.Collapsed;
            DecisionPage.Visibility = page == "Decision" ? Visibility.Visible : Visibility.Collapsed;
            DocumentInspector.Visibility = page == "Document" ? Visibility.Visible : Visibility.Collapsed;
            CriterionInspector.Visibility = page == "Rubric" ? Visibility.Visible : Visibility.Collapsed;
            FindingInspector.Visibility = page == "Findings" ? Visibility.Visible : Visibility.Collapsed;
            DecisionInspector.Visibility = page == "Decision" ? Visibility.Visible : Visibility.Collapsed;
            ConfigureLeftQueue();
            HighlightNavigation();
            if (page == "Rubric") RefreshCriteriaList();
            else if (page == "Findings") RefreshFindingsList();
            else if (page == "Decision")
            {
                RefreshCapsPanel();
                RefreshCompletion(ScoringEngine.Calculate(state, rubric));
            }
        }

        private void HighlightNavigation()
        {
            foreach (Button button in new[] { DocumentNav, RubricNav, FindingsNav, DecisionNav }) button.Background = Brushes.Transparent;
            Button active = currentView == "Document" ? DocumentNav : currentView == "Rubric" ? RubricNav : currentView == "Findings" ? FindingsNav : DecisionNav;
            active.Background = new SolidColorBrush(Color.FromRgb(231, 222, 213));
        }

        private void ConfigureLeftQueue()
        {
            bool document = currentView == "Document";
            QueueHeading.Text = document ? "DOCUMENT OUTLINE" : "CATEGORIES";
            OutlineList.Visibility = document ? Visibility.Visible : Visibility.Collapsed;
            CategoryQueue.Visibility = document ? Visibility.Collapsed : Visibility.Visible;
        }

        private void DocumentNav_Click(object sender, RoutedEventArgs e) { ShowPage("Document"); }
        private void RubricNav_Click(object sender, RoutedEventArgs e) { ShowPage("Rubric"); }
        private void FindingsNav_Click(object sender, RoutedEventArgs e) { ShowPage("Findings"); }
        private void DecisionNav_Click(object sender, RoutedEventArgs e) { ShowPage("Decision"); }

        private void RefreshCategoryQueue()
        {
            if (rubric == null) return;
            List<CategoryNavItem> items = new List<CategoryNavItem>();
            foreach (CategoryDefinition category in rubric.Categories)
            {
                int rated = 0;
                foreach (CriterionDefinition criterion in category.Criteria)
                    if (ScoringEngine.GetAnswer(state, rubric, category, criterion).Rating >= 0) rated++;
                items.Add(new CategoryNavItem { Definition = category, Name = category.Number + ". " + category.Name, Progress = rated == category.Criteria.Count ? "✓ " + rated + "/" + category.Criteria.Count : rated + "/" + category.Criteria.Count });
            }
            CategoryQueue.ItemsSource = items;
            CategoryQueue.SelectedItem = items.FirstOrDefault(delegate(CategoryNavItem item) { return item.Definition == selectedCategory; });
        }

        private void CategoryQueue_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            CategoryNavItem item = CategoryQueue.SelectedItem as CategoryNavItem;
            if (item == null || item.Definition == selectedCategory) return;
            selectedCategory = item.Definition;
            selectedCriterion = selectedCategory.Criteria.Count == 0 ? null : selectedCategory.Criteria[0];
            RefreshCriteriaList();
            LoadCriterionInspector();
        }

        private void RefreshCriteriaList()
        {
            if (state == null || rubric == null || selectedCategory == null || currentView != "Rubric") return;
            string filter = SelectedText(CriterionFilter);
            string global = GlobalSearchBox.Text.Trim();
            List<CriterionRowItem> items = new List<CriterionRowItem>();
            foreach (CriterionDefinition criterion in selectedCategory.Criteria)
            {
                CriterionAnswer answer = ScoringEngine.GetAnswer(state, rubric, selectedCategory, criterion);
                if (!MatchesCriterionFilter(selectedCategory, criterion, answer, filter, global)) continue;
                items.Add(new CriterionRowItem(selectedCategory, criterion, answer));
            }
            CriteriaList.ItemsSource = items;
            CriterionRowItem selected = items.FirstOrDefault(delegate(CriterionRowItem item) { return item.Definition == selectedCriterion; });
            if (selected == null && items.Count > 0)
            {
                selected = items[0];
                selectedCriterion = selected.Definition;
            }
            CriteriaList.SelectedItem = selected;
            int rated = selectedCategory.Criteria.Count(delegate(CriterionDefinition c) { return ScoringEngine.GetAnswer(state, rubric, selectedCategory, c).Rating >= 0; });
            RubricHeading.Text = selectedCategory.Number + ". " + selectedCategory.Name;
            RubricDescription.Text = selectedCategory.Description;
            CategoryProgressText.Text = rated + " of " + selectedCategory.Criteria.Count + " rated · weight " + selectedCategory.Weight + " points";
            LoadCriterionInspector();
        }

        private bool MatchesCriterionFilter(CategoryDefinition category, CriterionDefinition criterion, CriterionAnswer answer, string filter, string global)
        {
            if (filter == "Unrated" && answer.Rating >= 0) return false;
            if (filter == "Evidence missing" && !((answer.Rating <= 1 || answer.Rating == 4) && answer.Rating >= 0 && String.IsNullOrWhiteSpace(answer.Evidence))) return false;
            if (filter == "Low ratings" && !(answer.Rating >= 0 && answer.Rating <= 1)) return false;
            if (filter == "Canon-related")
            {
                string combined = category.Name + " " + criterion.Name + " " + criterion.Question;
                if (combined.IndexOf("canon", StringComparison.OrdinalIgnoreCase) < 0 && combined.IndexOf("lore", StringComparison.OrdinalIgnoreCase) < 0 && combined.IndexOf("version", StringComparison.OrdinalIgnoreCase) < 0 && combined.IndexOf("evidence", StringComparison.OrdinalIgnoreCase) < 0 && combined.IndexOf("classification", StringComparison.OrdinalIgnoreCase) < 0) return false;
            }
            if (!String.IsNullOrWhiteSpace(global))
            {
                string combined = category.Name + " " + criterion.Name + " " + criterion.Question + " " + answer.Evidence;
                if (combined.IndexOf(global, StringComparison.OrdinalIgnoreCase) < 0) return false;
            }
            return true;
        }

        private void CriteriaList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            CriterionRowItem item = CriteriaList.SelectedItem as CriterionRowItem;
            if (item == null) return;
            selectedCriterion = item.Definition;
            LoadCriterionInspector();
        }

        private void LoadCriterionInspector()
        {
            if (state == null || selectedCategory == null || selectedCriterion == null) return;
            loadingUi = true;
            CriterionAnswer answer = ScoringEngine.GetAnswer(state, rubric, selectedCategory, selectedCriterion);
            CriterionNameText.Text = selectedCriterion.Name;
            CriterionQuestionText.Text = selectedCriterion.Question;
            EvidenceBox.Text = answer.Evidence ?? "";
            foreach (Button button in new[] { Rating0, Rating1, Rating2, Rating3, Rating4 })
            {
                int value = Int32.Parse(button.Tag.ToString());
                bool active = answer.Rating == value;
                button.Background = active ? (Brush)FindResource("CopperBrush") : (Brush)FindResource("PaperBrush");
                button.Foreground = active ? Brushes.White : (Brush)FindResource("TextBrush");
                button.FontWeight = active ? FontWeights.Bold : FontWeights.Normal;
            }
            loadingUi = false;
        }

        private void Rating_Click(object sender, RoutedEventArgs e)
        {
            Button button = sender as Button;
            if (button == null) return;
            SetCurrentRating(Int32.Parse(button.Tag.ToString()));
        }

        private void SetCurrentRating(int rating)
        {
            if (selectedCategory == null || selectedCriterion == null) return;
            ScoringEngine.GetAnswer(state, rubric, selectedCategory, selectedCriterion).Rating = rating;
            MarkDirty("Rating changed");
            RefreshAll();
        }

        private void EvidenceBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (loadingUi || state == null || selectedCategory == null || selectedCriterion == null) return;
            ScoringEngine.GetAnswer(state, rubric, selectedCategory, selectedCriterion).Evidence = EvidenceBox.Text;
            MarkDirty("Evidence updated");
        }

        private void CriterionFilter_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (IsLoaded) RefreshCriteriaList();
        }

        private void NextUnresolved_Click(object sender, RoutedEventArgs e) { MoveToUnresolved(); }

        private void MoveToUnresolved()
        {
            if (rubric == null) return;
            int categoryStart = selectedCategory == null ? 0 : rubric.Categories.IndexOf(selectedCategory);
            for (int offset = 0; offset < rubric.Categories.Count; offset++)
            {
                CategoryDefinition category = rubric.Categories[(categoryStart + offset) % rubric.Categories.Count];
                foreach (CriterionDefinition criterion in category.Criteria)
                {
                    CriterionAnswer answer = ScoringEngine.GetAnswer(state, rubric, category, criterion);
                    if (answer.Rating < 0 || ((answer.Rating <= 1 || answer.Rating == 4) && String.IsNullOrWhiteSpace(answer.Evidence)))
                    {
                        selectedCategory = category;
                        selectedCriterion = criterion;
                        ShowPage("Rubric");
                        RefreshAll();
                        CriteriaList.ScrollIntoView(CriteriaList.SelectedItem);
                        return;
                    }
                }
            }
            StatusText.Text = "Every criterion is rated and required evidence is attached.";
        }

        private void PreviousCriterion_Click(object sender, RoutedEventArgs e) { MoveCriterion(-1); }
        private void NextCriterion_Click(object sender, RoutedEventArgs e) { MoveCriterion(1); }

        private void MoveCriterion(int delta)
        {
            if (rubric == null || selectedCategory == null || selectedCriterion == null) return;
            List<Tuple<CategoryDefinition, CriterionDefinition>> flat = FlattenCriteria();
            int index = flat.FindIndex(delegate(Tuple<CategoryDefinition, CriterionDefinition> pair) { return pair.Item1 == selectedCategory && pair.Item2 == selectedCriterion; });
            if (index < 0) return;
            int next = Math.Max(0, Math.Min(flat.Count - 1, index + delta));
            selectedCategory = flat[next].Item1;
            selectedCriterion = flat[next].Item2;
            RefreshAll();
            CriteriaList.ScrollIntoView(CriteriaList.SelectedItem);
        }

        private List<Tuple<CategoryDefinition, CriterionDefinition>> FlattenCriteria()
        {
            List<Tuple<CategoryDefinition, CriterionDefinition>> result = new List<Tuple<CategoryDefinition, CriterionDefinition>>();
            foreach (CategoryDefinition category in rubric.Categories)
                foreach (CriterionDefinition criterion in category.Criteria) result.Add(Tuple.Create(category, criterion));
            return result;
        }

        private void LoadSourceDocument()
        {
            sourceDocument = null;
            sourceRuns.Clear();
            OutlineList.ItemsSource = null;
            FlowDocument flow = new FlowDocument();
            flow.PagePadding = new Thickness(0);
            flow.FontFamily = new FontFamily("Segoe UI");
            flow.FontSize = 15;
            SourceViewer.Document = flow;
            if (state == null || String.IsNullOrWhiteSpace(state.SourcePath))
            {
                SourceFileText.Text = "No source connected";
                SourceHealthText.Text = "Choose a DOCX or text document to begin.";
                flow.Blocks.Add(new Paragraph(new Run("Connect a source document to read and annotate it here.")) { Foreground = (Brush)FindResource("MutedBrush") });
                return;
            }
            SourceFileText.Text = Path.GetFileName(state.SourcePath);
            PropertySourceText.Text = state.SourcePath;
            if (!File.Exists(state.SourcePath))
            {
                SourceHealthText.Text = "Source missing — the review remains usable.";
                flow.Blocks.Add(new Paragraph(new Run("The source file is missing. Reconnect it to restore document viewing and anchored selections.")) { Foreground = (Brush)FindResource("SignalBrush") });
                return;
            }
            try
            {
                bool changed = ReviewStorage.SourceHasChanged(state);
                sourceDocument = SourceDocument.Load(state.SourcePath);
                foreach (SourceParagraph source in sourceDocument.Paragraphs)
                {
                    Run run = new Run(source.Text);
                    sourceRuns.Add(run);
                    Paragraph paragraph = new Paragraph(run);
                    paragraph.Tag = source;
                    paragraph.Margin = source.IsHeading ? new Thickness(0, 22, 0, 9) : new Thickness(0, 0, 0, 12);
                    paragraph.LineHeight = 23;
                    if (source.IsHeading)
                    {
                        paragraph.FontSize = source.Style.ToLowerInvariant() == "title" ? 27 : 20;
                        paragraph.FontWeight = FontWeights.SemiBold;
                        paragraph.Foreground = (Brush)FindResource("InkBrush");
                    }
                    flow.Blocks.Add(paragraph);
                }
                OutlineList.ItemsSource = sourceDocument.Paragraphs.Where(delegate(SourceParagraph p) { return p.IsHeading; }).ToList();
                SourceHealthText.Text = changed ? "The source changed since it was connected. Re-index it before relying on old anchors." : sourceDocument.Paragraphs.Count + " paragraphs indexed locally";
                if (changed) ShowProblem("The connected source has changed since this review was last indexed.", null, delegate { ReviewStorage.CaptureSourceFingerprint(state); LoadSourceDocument(); MarkDirty("Source re-indexed"); });
            }
            catch (Exception ex)
            {
                SourceHealthText.Text = "Integrated preview unavailable — open externally or choose another file.";
                flow.Blocks.Add(new Paragraph(new Run(ex.Message)) { Foreground = (Brush)FindResource("SignalBrush") });
            }
        }

        private void ChooseSource_Click(object sender, RoutedEventArgs e)
        {
            if (state == null) return;
            OpenFileDialog dialog = new OpenFileDialog();
            dialog.Title = "Connect source document";
            dialog.Filter = "Reviewable documents|*.docx;*.txt;*.md;*.markdown;*.log|All files|*.*";
            if (dialog.ShowDialog(this) == true)
            {
                state.SourcePath = dialog.FileName;
                ReviewStorage.CaptureSourceFingerprint(state);
                LoadSourceDocument();
                MarkDirty("Source connected");
                RefreshAll();
            }
        }

        private void OpenSource_Click(object sender, RoutedEventArgs e)
        {
            if (state == null || String.IsNullOrWhiteSpace(state.SourcePath) || !File.Exists(state.SourcePath))
            {
                ShowProblem("The source is missing. Reconnect it before opening.", null, delegate { ChooseSource_Click(sender, e); });
                return;
            }
            try { Process.Start(new ProcessStartInfo(state.SourcePath) { UseShellExecute = true }); }
            catch (Exception ex) { ShowProblem("Windows could not open the source document.", ex, delegate { OpenSource_Click(sender, e); }); }
        }

        private void SourceViewer_SelectionChanged(object sender, RoutedEventArgs e) { RefreshSelectionInspector(); }

        private void RefreshSelectionInspector()
        {
            if (state == null) return;
            string selected = SourceViewer.Selection == null ? "" : SourceViewer.Selection.Text.Trim();
            SelectionPreview.Text = selected;
            SelectionLocationText.Text = String.IsNullOrWhiteSpace(selected) ? "Select text in the source" : (sourceDocument == null ? "Source selection" : sourceDocument.FindLocation(selected));
        }

        private void SourceFind_Click(object sender, RoutedEventArgs e) { sourceSearchIndex = -1; FindNextInSource(); }
        private void SourceFindNext_Click(object sender, RoutedEventArgs e) { FindNextInSource(); }

        private void FindNextInSource()
        {
            string query = SourceSearchBox.Text.Trim();
            if (String.IsNullOrWhiteSpace(query) || sourceRuns.Count == 0) return;
            for (int offset = 1; offset <= sourceRuns.Count; offset++)
            {
                int index = (sourceSearchIndex + offset + sourceRuns.Count) % sourceRuns.Count;
                Run run = sourceRuns[index];
                int found = run.Text.IndexOf(query, StringComparison.OrdinalIgnoreCase);
                if (found < 0) continue;
                TextPointer start = run.ContentStart.GetPositionAtOffset(found, LogicalDirection.Forward);
                TextPointer end = run.ContentStart.GetPositionAtOffset(found + query.Length, LogicalDirection.Forward);
                if (start != null && end != null)
                {
                    SourceViewer.Selection.Select(start, end);
                    start.Paragraph.BringIntoView();
                    SourceViewer.Focus();
                    sourceSearchIndex = index;
                    StatusText.Text = "Found in " + ((SourceParagraph)start.Paragraph.Tag).Location;
                    return;
                }
            }
            StatusText.Text = "No results for “" + query + "”.";
        }

        private void OutlineList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            SourceParagraph selected = OutlineList.SelectedItem as SourceParagraph;
            if (selected == null) return;
            foreach (Block block in SourceViewer.Document.Blocks)
                if (block.Tag == selected) { block.BringIntoView(); break; }
        }

        private void CreateFindingFromSelection_Click(object sender, RoutedEventArgs e)
        {
            CreateFinding(SourceViewer.Selection == null ? "" : SourceViewer.Selection.Text.Trim(), selectedCriterion);
        }

        private void AddFinding_Click(object sender, RoutedEventArgs e) { CreateFinding("", null); }
        private void AddRelatedFinding_Click(object sender, RoutedEventArgs e) { CreateFinding("", selectedCriterion); }

        private void CreateFinding(string excerpt, CriterionDefinition related)
        {
            if (state == null) return;
            CommentEntry finding = new CommentEntry();
            finding.ExactSelection = excerpt ?? "";
            finding.SourceLocation = sourceDocument == null ? "" : sourceDocument.FindLocation(excerpt);
            if (related != null && selectedCategory != null) finding.RelatedCriterionKey = ScoringEngine.AnswerKey(rubric.Key, selectedCategory, related);
            state.Comments.Add(finding);
            selectedFinding = finding;
            MarkDirty("Finding added");
            ShowPage("Findings");
            RefreshAll();
            SelectFinding(finding);
        }

        private void AttachSelection_Click(object sender, RoutedEventArgs e)
        {
            if (selectedCategory == null || selectedCriterion == null) return;
            string excerpt = SourceViewer.Selection == null ? "" : SourceViewer.Selection.Text.Trim();
            if (String.IsNullOrWhiteSpace(excerpt)) { StatusText.Text = "Select source text before attaching evidence."; return; }
            string location = sourceDocument == null ? "Source selection" : sourceDocument.FindLocation(excerpt);
            CriterionAnswer answer = ScoringEngine.GetAnswer(state, rubric, selectedCategory, selectedCriterion);
            string attachment = "Evidence — " + location + ": “" + excerpt + "”";
            answer.Evidence = String.IsNullOrWhiteSpace(answer.Evidence) ? attachment : answer.Evidence.TrimEnd() + Environment.NewLine + Environment.NewLine + attachment;
            MarkDirty("Evidence attached");
            EvidenceBox.Text = answer.Evidence;
            ShowPage("Rubric");
            RefreshAll();
        }

        private void RefreshFindingsList()
        {
            if (state == null || currentView != "Findings") return;
            string filter = SelectedText(FindingFilter);
            string global = GlobalSearchBox.Text.Trim();
            List<FindingRowItem> items = new List<FindingRowItem>();
            foreach (CommentEntry entry in state.Comments)
            {
                if (filter == "Open" && entry.Status == "Resolved") continue;
                if (filter == "Canon" && entry.Type != "Canon") continue;
                if (filter == "High priority" && entry.Priority != "P0 — Blocking" && entry.Priority != "P1 — High") continue;
                if (filter == "Resolved" && entry.Status != "Resolved") continue;
                if (!String.IsNullOrWhiteSpace(global))
                {
                    string combined = entry.ExactSelection + " " + entry.ReviewerDirection + " " + entry.MechanicalCorrection + " " + entry.CanonReference;
                    if (combined.IndexOf(global, StringComparison.OrdinalIgnoreCase) < 0) continue;
                }
                items.Add(new FindingRowItem(entry));
            }
            FindingsList.ItemsSource = items;
            FindingRowItem selected = items.FirstOrDefault(delegate(FindingRowItem item) { return item.Entry == selectedFinding; });
            FindingsList.SelectedItem = selected;
            if (selected == null && items.Count > 0) FindingsList.SelectedIndex = 0;
            if (items.Count == 0) { selectedFinding = null; ClearFindingInspector(); }
        }

        private void FindingFilter_SelectionChanged(object sender, SelectionChangedEventArgs e) { if (IsLoaded) RefreshFindingsList(); }

        private void FindingsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            FindingRowItem item = FindingsList.SelectedItem as FindingRowItem;
            if (item == null) return;
            selectedFinding = item.Entry;
            LoadFindingInspector();
        }

        private void SelectFinding(CommentEntry finding)
        {
            foreach (FindingRowItem item in FindingsList.Items)
                if (item.Entry == finding) { FindingsList.SelectedItem = item; FindingsList.ScrollIntoView(item); break; }
            LoadFindingInspector();
        }

        private void LoadFindingInspector()
        {
            if (selectedFinding == null) { ClearFindingInspector(); return; }
            findingLoading = true;
            FindingSelectionBox.Text = selectedFinding.ExactSelection ?? "";
            FindingLocationBox.Text = selectedFinding.SourceLocation ?? "";
            SelectCombo(FindingTypeBox, selectedFinding.Type, "Comment");
            SelectCombo(FindingPriorityBox, selectedFinding.Priority, "P2 — Moderate");
            FindingDirectionBox.Text = selectedFinding.ReviewerDirection ?? "";
            FindingCorrectionBox.Text = selectedFinding.MechanicalCorrection ?? "";
            SelectCombo(FindingStatusBox, selectedFinding.Status, "Open");
            SelectCombo(CanonClassBox, selectedFinding.CanonClassification, "Reasonable inference");
            CanonReferenceBox.Text = selectedFinding.CanonReference ?? "";
            SelectCombo(CanonSeverityBox, selectedFinding.Severity, "Moderate");
            SelectCapCombo(selectedFinding.ActivatedCapKey);
            CanonFields.Visibility = selectedFinding.Type == "Canon" ? Visibility.Visible : Visibility.Collapsed;
            findingLoading = false;
        }

        private void ClearFindingInspector()
        {
            findingLoading = true;
            FindingSelectionBox.Text = "";
            FindingLocationBox.Text = "";
            FindingDirectionBox.Text = "";
            FindingCorrectionBox.Text = "";
            CanonFields.Visibility = Visibility.Collapsed;
            findingLoading = false;
        }

        private void FindingEditor_TextChanged(object sender, TextChangedEventArgs e) { SaveFindingEditor(false); }
        private void FindingEditor_Changed(object sender, SelectionChangedEventArgs e) { SaveFindingEditor(true); }

        private void SaveFindingEditor(bool refreshList)
        {
            if (findingLoading || selectedFinding == null) return;
            selectedFinding.ExactSelection = FindingSelectionBox.Text;
            selectedFinding.SourceLocation = FindingLocationBox.Text;
            selectedFinding.Type = SelectedText(FindingTypeBox);
            selectedFinding.Priority = SelectedText(FindingPriorityBox);
            selectedFinding.ReviewerDirection = FindingDirectionBox.Text;
            selectedFinding.MechanicalCorrection = FindingCorrectionBox.Text;
            selectedFinding.Status = SelectedText(FindingStatusBox);
            selectedFinding.CanonClassification = SelectedText(CanonClassBox);
            selectedFinding.CanonReference = CanonReferenceBox.Text;
            selectedFinding.Severity = SelectedText(CanonSeverityBox);
            ComboBoxItem capItem = FindingCapBox.SelectedItem as ComboBoxItem;
            selectedFinding.ActivatedCapKey = capItem == null || capItem.Tag == null ? "" : capItem.Tag.ToString();
            CanonFields.Visibility = selectedFinding.Type == "Canon" ? Visibility.Visible : Visibility.Collapsed;
            if (!String.IsNullOrWhiteSpace(selectedFinding.ActivatedCapKey)) state.Caps[selectedFinding.ActivatedCapKey] = true;
            MarkDirty("Finding updated");
            if (refreshList) RefreshAll();
        }

        private void DeleteFinding_Click(object sender, RoutedEventArgs e)
        {
            if (selectedFinding == null) return;
            deletedFindingIndex = state.Comments.IndexOf(selectedFinding);
            deletedFinding = selectedFinding;
            state.Comments.Remove(selectedFinding);
            selectedFinding = null;
            UndoNotice.Visibility = Visibility.Visible;
            UndoDeleteButton.Visibility = Visibility.Visible;
            MarkDirty("Finding deleted — Undo is available");
            RefreshAll();
        }

        private void UndoDelete_Click(object sender, RoutedEventArgs e) { RestoreDeletedFinding(); }

        private void RestoreDeletedFinding()
        {
            if (deletedFinding == null) return;
            int index = Math.Max(0, Math.Min(deletedFindingIndex, state.Comments.Count));
            state.Comments.Insert(index, deletedFinding);
            selectedFinding = deletedFinding;
            deletedFinding = null;
            UndoNotice.Visibility = Visibility.Collapsed;
            UndoDeleteButton.Visibility = Visibility.Collapsed;
            MarkDirty("Finding restored");
            RefreshAll();
            SelectFinding(selectedFinding);
        }

        private void PopulateCapChoices()
        {
            FindingCapBox.Items.Clear();
            FindingCapBox.Items.Add(new ComboBoxItem { Content = "No tier cap", Tag = "", IsSelected = true });
            foreach (CapDefinition cap in RubricData.Caps()) FindingCapBox.Items.Add(new ComboBoxItem { Content = cap.Label + (cap.Ineligible ? " — not eligible" : " — maximum " + cap.MaximumTier), Tag = cap.Key });
        }

        private void RefreshCapsPanel()
        {
            if (state == null || currentView != "Decision") return;
            loadingUi = true;
            CapsPanel.Children.Clear();
            foreach (CapDefinition cap in RubricData.Caps())
            {
                bool active;
                state.Caps.TryGetValue(cap.Key, out active);
                CommentEntry cause = state.Comments.FirstOrDefault(delegate(CommentEntry c) { return c.Status != "Resolved" && c.ActivatedCapKey == cap.Key; });
                StackPanel content = new StackPanel();
                content.Children.Add(new TextBlock { Text = cap.Label + (cap.Ineligible ? " · not eligible" : " · maximum tier " + cap.MaximumTier), FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
                content.Children.Add(new TextBlock { Text = cause == null ? cap.Description : "Triggered by finding " + cause.Id.Substring(0, Math.Min(7, cause.Id.Length)).ToUpperInvariant() + ": “" + Short(cause.ExactSelection, 90) + "”", Foreground = (Brush)FindResource("MutedBrush"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
                CheckBox box = new CheckBox { Tag = cap.Key, IsChecked = active, Content = content, Margin = new Thickness(0, 0, 0, 8), Padding = new Thickness(12), Background = Brushes.White };
                box.Checked += CapCheck_Changed;
                box.Unchecked += CapCheck_Changed;
                CapsPanel.Children.Add(new Border { BorderBrush = (Brush)FindResource("BorderBrush"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), Child = box, Margin = new Thickness(0, 0, 0, 8) });
            }
            loadingUi = false;
        }

        private void CapCheck_Changed(object sender, RoutedEventArgs e)
        {
            if (loadingUi || state == null) return;
            CheckBox box = sender as CheckBox;
            state.Caps[box.Tag.ToString()] = box.IsChecked == true;
            MarkDirty("Eligibility rule changed");
            ScoreResult score = ScoringEngine.Calculate(state, rubric);
            UpdateTopScore(score);
            RefreshCompletion(score);
        }

        private void RefreshCompletion(ScoreResult score)
        {
            if (state == null) return;
            List<string> checks = new List<string>();
            int remaining = score.TotalCriteria - score.RatedCriteria;
            checks.Add(remaining == 0 ? "✓ All criteria rated" : "○ " + remaining + " criteria still unrated");
            checks.Add(score.EvidenceWarnings.Count == 0 ? "✓ Required evidence attached" : "○ " + score.EvidenceWarnings.Count + " evidence notes needed");
            int unresolvedCaps = state.Caps.Count(delegate(KeyValuePair<string, bool> cap) { return cap.Value; });
            checks.Add(unresolvedCaps == 0 ? "✓ No active tier caps" : "! " + unresolvedCaps + " active tier cap" + (unresolvedCaps == 1 ? "" : "s"));
            int blocking = state.Comments.Count(delegate(CommentEntry c) { return c.Status != "Resolved" && c.Priority == "P0 — Blocking"; });
            checks.Add(blocking == 0 ? "✓ No blocking findings" : "! " + blocking + " blocking finding" + (blocking == 1 ? "" : "s"));
            checks.Add(String.IsNullOrWhiteSpace(state.OverallNote) ? "○ Overall assessment is unfinished" : "✓ Overall assessment written");
            checks.Add(String.IsNullOrWhiteSpace(state.HighestPriorityRevisions) ? "○ Priority revisions are unfinished" : "✓ Priority revisions written");
            if (String.IsNullOrWhiteSpace(state.SourcePath)) checks.Add("○ No source document connected");
            else if (!File.Exists(state.SourcePath)) checks.Add("! Reconnect missing source: " + Path.GetFileName(state.SourcePath));
            CompletionList.ItemsSource = checks;
            if (score.Complete)
            {
                DecisionTierText.Text = score.FinalTier + " · " + score.RawTotal.ToString("0.0") + "/100";
                DecisionVerdictText.Text = score.Verdict + (score.AppliedRules.Count == 0 ? "" : Environment.NewLine + String.Join(Environment.NewLine, score.AppliedRules.ToArray()));
            }
            else
            {
                DecisionTierText.Text = score.RatedCriteria == 0 ? "Unscored" : "Decision incomplete";
                DecisionVerdictText.Text = score.RatedCriteria + " of " + score.TotalCriteria + " criteria rated. Finish the checklist before assigning a tier.";
            }
        }

        private void SummaryBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (loadingUi || state == null) return;
            state.OverallNote = OverallNoteBox.Text;
            state.BestElements = BestElementsBox.Text;
            state.HighestPriorityRevisions = PriorityRevisionsBox.Text;
            state.NextMilestone = NextMilestoneBox.Text;
            MarkDirty("Summary updated");
        }

        private void LoadSummaryFromState()
        {
            OverallNoteBox.Text = state.OverallNote;
            BestElementsBox.Text = state.BestElements;
            PriorityRevisionsBox.Text = state.HighestPriorityRevisions;
            NextMilestoneBox.Text = state.NextMilestone;
        }

        private void Properties_Click(object sender, RoutedEventArgs e) { PropertiesDrawer.Visibility = PropertiesDrawer.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible; }
        private void PropertiesClose_Click(object sender, RoutedEventArgs e) { PropertiesDrawer.Visibility = Visibility.Collapsed; }

        private void LoadPropertiesFromState()
        {
            PropertyTitleBox.Text = state.Title;
            PropertyAuthorBox.Text = state.Author;
            PropertyReviewerBox.Text = state.Reviewer;
            PropertyDateBox.Text = state.ReviewDate;
            SelectCombo(PropertyTypeBox, state.ReviewType, "Entry");
            SelectCombo(PropertyStatusBox, state.ReviewStatus, "Official submission");
            PropertyEffectBox.Text = state.IntendedEffect;
            PropertySourceText.Text = String.IsNullOrWhiteSpace(state.SourcePath) ? "No source connected" : state.SourcePath;
        }

        private void Properties_TextChanged(object sender, TextChangedEventArgs e) { SaveProperties(false); }
        private void Properties_Changed(object sender, SelectionChangedEventArgs e) { SaveProperties(true); }

        private void SaveProperties(bool typeMayChange)
        {
            if (loadingUi || state == null) return;
            string previousType = state.ReviewType;
            state.Title = PropertyTitleBox.Text;
            state.Author = PropertyAuthorBox.Text;
            state.Reviewer = PropertyReviewerBox.Text;
            state.ReviewDate = PropertyDateBox.Text;
            state.ReviewType = SelectedText(PropertyTypeBox);
            state.ReviewStatus = SelectedText(PropertyStatusBox);
            state.IntendedEffect = PropertyEffectBox.Text;
            if (typeMayChange && previousType != state.ReviewType)
            {
                rubric = RubricData.Get(state.ReviewType);
                selectedCategory = rubric.Categories[0];
                selectedCriterion = selectedCategory.Criteria[0];
            }
            MarkDirty("Properties updated");
            TitleText.Text = String.IsNullOrWhiteSpace(state.Title) ? "Untitled review" : state.Title;
            if (typeMayChange) RefreshAll();
        }

        private void Save_Click(object sender, RoutedEventArgs e) { SaveReview(false); }

        private bool SaveReview(bool saveAs)
        {
            if (state == null) return false;
            string path = currentPath;
            if (saveAs || String.IsNullOrWhiteSpace(path))
            {
                SaveFileDialog dialog = new SaveFileDialog();
                dialog.Title = "Save CHC review";
                dialog.Filter = "CHC review|*.chcreview";
                dialog.FileName = SafeFileName(String.IsNullOrWhiteSpace(state.Title) ? "Untitled review" : state.Title) + ".chcreview";
                if (dialog.ShowDialog(this) != true) return false;
                path = dialog.FileName;
            }
            try
            {
                ReviewStorage.Save(path, state);
                ReviewStorage.DeleteRecovery(state);
                currentPath = path;
                dirty = false;
                recoverySaved = false;
                recoveryTimer.Stop();
                SetSaveLabel("Saved " + DateTime.Now.ToString("t"));
                StatusText.Text = "Review saved safely.";
                return true;
            }
            catch (Exception ex)
            {
                ShowProblem("The review could not be saved. Your recovery copy is preserved.", ex, delegate { SaveReview(saveAs); });
                return false;
            }
        }

        private void MarkDirty(string status)
        {
            if (loadingUi || state == null) return;
            dirty = true;
            recoverySaved = false;
            SetSaveLabel("Saving recovery…");
            StatusText.Text = status;
            recoveryTimer.Stop();
            recoveryTimer.Start();
        }

        private void RecoveryTimer_Tick(object sender, EventArgs e)
        {
            recoveryTimer.Stop();
            if (!dirty || state == null) return;
            try
            {
                ReviewStorage.SaveRecovery(state);
                dirty = false;
                recoverySaved = true;
                SetSaveLabel("Recovered locally " + DateTime.Now.ToString("t"));
                StatusText.Text = "Recovery copy updated.";
            }
            catch (Exception ex)
            {
                ShowProblem("Autosave failed. Keep this window open or save the review to another folder.", ex, delegate { RecoveryTimer_Tick(null, EventArgs.Empty); });
            }
        }

        private void SetSaveLabel(string text) { SaveStateText.Text = text; }

        private void Export_Click(object sender, RoutedEventArgs e) { ExportReport(false); }
        private void PreviewReport_Click(object sender, RoutedEventArgs e) { ExportReport(true); }

        private void ExportReport(bool preview)
        {
            if (state == null) return;
            try
            {
                string path;
                if (preview) path = Path.Combine(Path.GetTempPath(), "CHC-Review-Preview-" + state.Id + ".html");
                else
                {
                    SaveFileDialog dialog = new SaveFileDialog();
                    dialog.Title = "Export editorial review";
                    dialog.Filter = "HTML report|*.html";
                    dialog.FileName = SafeFileName(String.IsNullOrWhiteSpace(state.Title) ? "CHC Review" : state.Title + " Review") + ".html";
                    if (dialog.ShowDialog(this) != true) return;
                    path = dialog.FileName;
                }
                ReviewStorage.ExportHtml(path, state, rubric, ScoringEngine.Calculate(state, rubric));
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
                StatusText.Text = preview ? "Report preview opened." : "Review exported.";
            }
            catch (Exception ex) { ShowProblem("The editorial report could not be created.", ex, delegate { ExportReport(preview); }); }
        }

        private void ExportComments_Click(object sender, RoutedEventArgs e)
        {
            if (state == null) return;
            SaveFileDialog dialog = new SaveFileDialog();
            dialog.Title = "Export comment log";
            dialog.Filter = "CSV comment log|*.csv";
            dialog.FileName = SafeFileName(String.IsNullOrWhiteSpace(state.Title) ? "CHC comments" : state.Title + " comments") + ".csv";
            if (dialog.ShowDialog(this) != true) return;
            try { ReviewStorage.ExportCommentsCsv(dialog.FileName, state.Comments); StatusText.Text = "Comment log exported."; }
            catch (Exception ex) { ShowProblem("The comment log could not be exported.", ex, delegate { ExportComments_Click(sender, e); }); }
        }

        private void More_Click(object sender, RoutedEventArgs e)
        {
            ContextMenu menu = new ContextMenu();
            AddMenuItem(menu, "New review", delegate { NewReview_Click(sender, e); });
            AddMenuItem(menu, "Open review…", delegate { OpenReview_Click(sender, e); });
            AddMenuItem(menu, "Save As…", delegate { SaveReview(true); });
            menu.Items.Add(new Separator());
            AddMenuItem(menu, "Copy summary", delegate
            {
                if (state == null) return;
                Clipboard.SetText(ReviewStorage.BuildClipboardSummary(state, rubric, ScoringEngine.Calculate(state, rubric)));
                StatusText.Text = "Summary copied.";
            });
            AddMenuItem(menu, "Review library", delegate { LoadLibrary(); });
            menu.Items.Add(new Separator());
            AddMenuItem(menu, "About and privacy", delegate { MessageBox.Show(this, "CHC Review Studio\n\nA local-first archive workbench. Reviews, recovery copies, and exports stay on this computer. The application does not use network APIs or alter connected source documents.\n\nKeyboard: Ctrl+S save · Ctrl+Shift+S Save As · Alt+1–4 navigate · J/K criteria · 0–4 rate · E evidence · C finding · Ctrl+Z undo deletion.", "About CHC Review Studio", MessageBoxButton.OK, MessageBoxImage.Information); });
            menu.PlacementTarget = sender as UIElement;
            menu.IsOpen = true;
        }

        private static void AddMenuItem(ContextMenu menu, string header, Action action)
        {
            MenuItem item = new MenuItem { Header = header };
            item.Click += delegate { action(); };
            menu.Items.Add(item);
        }

        private void GlobalSearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (state == null) return;
            if (currentView == "Rubric") RefreshCriteriaList();
            if (currentView == "Findings") RefreshFindingsList();
        }

        private void Window_KeyDown(object sender, KeyEventArgs e)
        {
            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
            bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
            bool alt = (Keyboard.Modifiers & ModifierKeys.Alt) != 0;
            if (ctrl && shift && e.Key == Key.S) { SaveReview(true); e.Handled = true; return; }
            if (ctrl && !shift && e.Key == Key.S) { SaveReview(false); e.Handled = true; return; }
            if (ctrl && e.Key == Key.O) { OpenReview_Click(sender, e); e.Handled = true; return; }
            if (ctrl && e.Key == Key.P) { More_Click(sender, e); e.Handled = true; return; }
            if (ctrl && shift && e.Key == Key.F) { GlobalSearchBox.Focus(); GlobalSearchBox.SelectAll(); e.Handled = true; return; }
            if (ctrl && !shift && e.Key == Key.F) { ShowPage("Document"); SourceSearchBox.Focus(); SourceSearchBox.SelectAll(); e.Handled = true; return; }
            if (alt && e.SystemKey >= Key.D1 && e.SystemKey <= Key.D4)
            {
                int page = e.SystemKey - Key.D1;
                ShowPage(new[] { "Document", "Rubric", "Findings", "Decision" }[page]);
                e.Handled = true; return;
            }
            if (e.Key == Key.F6) { CyclePaneFocus(); e.Handled = true; return; }
            bool typing = Keyboard.FocusedElement is TextBoxBase || Keyboard.FocusedElement is ComboBox;
            if (ctrl && e.Key == Key.Z && !typing) { RestoreDeletedFinding(); e.Handled = true; return; }
            if (typing) return;
            if (currentView == "Rubric")
            {
                if (e.Key == Key.J) { MoveCriterion(1); e.Handled = true; return; }
                if (e.Key == Key.K) { MoveCriterion(-1); e.Handled = true; return; }
                if (e.Key == Key.E) { EvidenceBox.Focus(); e.Handled = true; return; }
                if (e.Key >= Key.D0 && e.Key <= Key.D4) { SetCurrentRating(e.Key - Key.D0); e.Handled = true; return; }
                if (e.Key >= Key.NumPad0 && e.Key <= Key.NumPad4) { SetCurrentRating(e.Key - Key.NumPad0); e.Handled = true; return; }
            }
            if (currentView == "Document" && e.Key == Key.C) { CreateFindingFromSelection_Click(sender, e); e.Handled = true; }
        }

        private void CyclePaneFocus()
        {
            if (currentView == "Document")
            {
                if (SourceViewer.IsKeyboardFocusWithin) OutlineList.Focus();
                else if (OutlineList.IsKeyboardFocusWithin) SelectionPreview.Focus();
                else SourceViewer.Focus();
            }
            else if (currentView == "Rubric")
            {
                if (CategoryQueue.IsKeyboardFocusWithin) CriteriaList.Focus();
                else if (CriteriaList.IsKeyboardFocusWithin) EvidenceBox.Focus();
                else CategoryQueue.Focus();
            }
            else if (currentView == "Findings") FindingsList.Focus();
            else CompletionList.Focus();
        }

        private void CollapseLeft_Click(object sender, RoutedEventArgs e)
        {
            leftCollapsed = !leftCollapsed;
            if (leftCollapsed)
            {
                LeftColumn.Width = new GridLength(74);
                QueueHeading.Visibility = Visibility.Collapsed;
                CategoryQueue.Visibility = Visibility.Collapsed;
                OutlineList.Visibility = Visibility.Collapsed;
                CollapseLeftButton.Content = "Expand";
                DocumentNav.Content = new TextBlock { Text = "DOC", HorizontalAlignment = HorizontalAlignment.Center, ToolTip = "Document" };
                RubricNav.Content = new TextBlock { Text = "RUB", HorizontalAlignment = HorizontalAlignment.Center, ToolTip = "Rubric" };
                FindingsNav.Content = new TextBlock { Text = "FND", HorizontalAlignment = HorizontalAlignment.Center, ToolTip = "Findings" };
                DecisionNav.Content = new TextBlock { Text = "DEC", HorizontalAlignment = HorizontalAlignment.Center, ToolTip = "Decision" };
            }
            else
            {
                LeftColumn.Width = new GridLength(244);
                QueueHeading.Visibility = Visibility.Visible;
                CollapseLeftButton.Content = "Collapse outline";
                DocumentNav.Content = NavContent("Document", DocumentStateText);
                RubricNav.Content = NavContent("Rubric", RubricCountText);
                FindingsNav.Content = NavContent("Findings", FindingsCountText);
                DecisionNav.Content = NavContent("Decision", DecisionStateText);
                ConfigureLeftQueue();
            }
        }

        private static DockPanel NavContent(string label, TextBlock stateText)
        {
            DockPanel panel = new DockPanel();
            stateText.HorizontalAlignment = HorizontalAlignment.Right;
            stateText.Foreground = new SolidColorBrush(Color.FromRgb(91, 104, 112));
            panel.Children.Add(stateText);
            DockPanel.SetDock(stateText, Dock.Right);
            panel.Children.Add(new TextBlock { Text = label, FontWeight = FontWeights.SemiBold });
            return panel;
        }

        private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            SavePaneWidths();
            if (state == null || (!dirty && recoverySaved)) return;
            if (!dirty) return;
            MessageBoxResult result = MessageBox.Show(this, "Save this review before closing?", "Unsaved review", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
            if (result == MessageBoxResult.Cancel) { e.Cancel = true; return; }
            if (result == MessageBoxResult.Yes && !SaveReview(false)) e.Cancel = true;
        }

        private void RestorePaneWidths()
        {
            try
            {
                string path = Path.Combine(ReviewStorage.LocalFolder, "layout.txt");
                if (!File.Exists(path)) return;
                string[] parts = File.ReadAllText(path).Split('|');
                double left, right;
                if (parts.Length == 2 && Double.TryParse(parts[0], out left) && Double.TryParse(parts[1], out right))
                {
                    if (left >= 180 && left <= 420) LeftColumn.Width = new GridLength(left);
                    if (right >= 280 && right <= 520) RightColumn.Width = new GridLength(right);
                }
            }
            catch { }
        }

        private void SavePaneWidths()
        {
            try { File.WriteAllText(Path.Combine(ReviewStorage.LocalFolder, "layout.txt"), LeftColumn.ActualWidth.ToString("0") + "|" + RightColumn.ActualWidth.ToString("0")); }
            catch { }
        }

        private void ShowProblem(string message, Exception details, Action retry)
        {
            ProblemText.Text = message;
            lastProblemDetails = details == null ? message : details.ToString();
            problemRetry = retry;
            ProblemRetryButton.Visibility = retry == null ? Visibility.Collapsed : Visibility.Visible;
            ProblemBar.Visibility = Visibility.Visible;
        }

        private void ProblemRetry_Click(object sender, RoutedEventArgs e) { if (problemRetry != null) problemRetry(); }
        private void ProblemDetails_Click(object sender, RoutedEventArgs e) { MessageBox.Show(this, lastProblemDetails, "Technical details", MessageBoxButton.OK, MessageBoxImage.Information); }
        private void ProblemDismiss_Click(object sender, RoutedEventArgs e) { ProblemBar.Visibility = Visibility.Collapsed; }

        private static void SelectCombo(ComboBox box, string value, string fallback)
        {
            foreach (object raw in box.Items)
            {
                ComboBoxItem item = raw as ComboBoxItem;
                if (item != null && String.Equals(item.Content.ToString(), value, StringComparison.OrdinalIgnoreCase)) { box.SelectedItem = item; return; }
            }
            foreach (object raw in box.Items)
            {
                ComboBoxItem item = raw as ComboBoxItem;
                if (item != null && String.Equals(item.Content.ToString(), fallback, StringComparison.OrdinalIgnoreCase)) { box.SelectedItem = item; return; }
            }
        }

        private void SelectCapCombo(string key)
        {
            foreach (ComboBoxItem item in FindingCapBox.Items)
                if (String.Equals(item.Tag == null ? "" : item.Tag.ToString(), key ?? "", StringComparison.OrdinalIgnoreCase)) { FindingCapBox.SelectedItem = item; return; }
            FindingCapBox.SelectedIndex = 0;
        }

        private static string SelectedText(ComboBox box)
        {
            ComboBoxItem item = box.SelectedItem as ComboBoxItem;
            return item == null || item.Content == null ? "" : item.Content.ToString();
        }

        private static string SafeFileName(string value)
        {
            foreach (char invalid in Path.GetInvalidFileNameChars()) value = value.Replace(invalid, '_');
            return value;
        }

        private static string Short(string value, int length)
        {
            if (String.IsNullOrWhiteSpace(value)) return "No excerpt";
            string clean = String.Join(" ", value.Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
            return clean.Length <= length ? clean : clean.Substring(0, length - 1) + "…";
        }

        private sealed class RecentReviewItem
        {
            public string Title { get; set; }
            public string Details { get; set; }
            public string Path { get; set; }
            public string Progress { get; set; }
            public bool IsRecovery { get; set; }
        }

        private sealed class CategoryNavItem
        {
            public CategoryDefinition Definition { get; set; }
            public string Name { get; set; }
            public string Progress { get; set; }
        }

        private sealed class CriterionRowItem
        {
            public CriterionDefinition Definition { get; private set; }
            public string Name { get { return Definition.Name; } }
            public string Question { get { return Definition.Question; } }
            public string RatingLabel { get; private set; }
            public string StatusGlyph { get; private set; }
            public Brush StatusBrush { get; private set; }

            public CriterionRowItem(CategoryDefinition category, CriterionDefinition definition, CriterionAnswer answer)
            {
                Definition = definition;
                RatingLabel = answer.Rating < 0 ? "Unrated" : answer.Rating + " / 4";
                bool evidenceMissing = answer.Rating >= 0 && (answer.Rating <= 1 || answer.Rating == 4) && String.IsNullOrWhiteSpace(answer.Evidence);
                StatusGlyph = answer.Rating < 0 ? "○" : evidenceMissing ? "!" : "✓";
                StatusBrush = new SolidColorBrush(answer.Rating < 0 ? Color.FromRgb(115, 128, 133) : evidenceMissing ? Color.FromRgb(138, 91, 22) : Color.FromRgb(52, 107, 82));
            }
        }

        private sealed class FindingRowItem
        {
            public CommentEntry Entry { get; private set; }
            public string Excerpt { get { return Short(Entry.ExactSelection, 100); } }
            public string Direction { get { return String.IsNullOrWhiteSpace(Entry.ReviewerDirection) ? "No reviewer direction yet" : Short(Entry.ReviewerDirection, 120); } }
            public string Location { get { return String.IsNullOrWhiteSpace(Entry.SourceLocation) ? "Unanchored" : Entry.SourceLocation; } }
            public string Type { get { return Entry.Type; } }
            public string Status { get { return Entry.Status; } }
            public Brush PriorityBrush { get; private set; }

            public FindingRowItem(CommentEntry entry)
            {
                Entry = entry;
                Color color = entry.Priority == "P0 — Blocking" ? Color.FromRgb(162, 61, 61) : entry.Priority == "P1 — High" ? Color.FromRgb(143, 70, 31) : entry.Priority == "P3 — Minor" ? Color.FromRgb(52, 107, 82) : Color.FromRgb(138, 91, 22);
                PriorityBrush = new SolidColorBrush(color);
            }
        }
    }
}
