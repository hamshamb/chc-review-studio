using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace CHCReviewStudio
{
    public partial class NewReviewWindow : Window
    {
        private int step = 1;
        public ReviewState ResultState { get; private set; }

        public NewReviewWindow()
        {
            InitializeComponent();
        }

        private void Browse_Click(object sender, RoutedEventArgs e)
        {
            OpenFileDialog dialog = new OpenFileDialog();
            dialog.Title = "Choose source document";
            dialog.Filter = "Reviewable documents|*.docx;*.txt;*.md;*.markdown;*.log|All files|*.*";
            if (dialog.ShowDialog(this) == true)
            {
                SourcePathBox.Text = dialog.FileName;
                if (String.IsNullOrWhiteSpace(TitleBox.Text)) TitleBox.Text = Path.GetFileNameWithoutExtension(dialog.FileName);
            }
        }

        private void Next_Click(object sender, RoutedEventArgs e)
        {
            if (step < 3) { step++; RenderStep(); return; }
            ReviewState state = new ReviewState();
            state.SourcePath = SourcePathBox.Text;
            state.ReviewType = Selected(TypeBox, "Entry");
            state.ReviewStatus = Selected(StatusBox, "Official submission");
            state.Title = TitleBox.Text.Trim();
            state.Author = AuthorBox.Text.Trim();
            state.Reviewer = ReviewerBox.Text.Trim();
            state.IntendedEffect = EffectBox.Text.Trim();
            if (!String.IsNullOrWhiteSpace(state.SourcePath) && File.Exists(state.SourcePath)) ReviewStorage.CaptureSourceFingerprint(state);
            ResultState = state;
            DialogResult = true;
        }

        private void Back_Click(object sender, RoutedEventArgs e)
        {
            if (step > 1) { step--; RenderStep(); }
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }

        private void RenderStep()
        {
            SourceStep.Visibility = step == 1 ? Visibility.Visible : Visibility.Collapsed;
            RubricStep.Visibility = step == 2 ? Visibility.Visible : Visibility.Collapsed;
            DetailsStep.Visibility = step == 3 ? Visibility.Visible : Visibility.Collapsed;
            BackButton.Visibility = step == 1 ? Visibility.Collapsed : Visibility.Visible;
            NextButton.Content = step == 3 ? "Create review" : "Next";
            Step1Label.Text = step == 1 ? "1  SOURCE     2  RUBRIC     3  DETAILS" :
                step == 2 ? "1  SOURCE     2  RUBRIC     3  DETAILS" : "1  SOURCE     2  RUBRIC     3  DETAILS";
        }

        private static string Selected(ComboBox box, string fallback)
        {
            ComboBoxItem item = box.SelectedItem as ComboBoxItem;
            return item == null ? fallback : item.Content.ToString();
        }
    }
}
