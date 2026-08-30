using System;
using System.Collections.Generic;

namespace CHCReviewStudio
{
    public sealed class CriterionDefinition
    {
        public string Name { get; set; }
        public string Question { get; set; }

        public CriterionDefinition() { }

        public CriterionDefinition(string name, string question)
        {
            Name = name;
            Question = question;
        }
    }

    public sealed class CategoryDefinition
    {
        public int Number { get; set; }
        public string Name { get; set; }
        public int Weight { get; set; }
        public string Description { get; set; }
        public List<CriterionDefinition> Criteria { get; set; }

        public CategoryDefinition()
        {
            Criteria = new List<CriterionDefinition>();
        }

        public CategoryDefinition(int number, string name, int weight, string description, params CriterionDefinition[] criteria)
        {
            Number = number;
            Name = name;
            Weight = weight;
            Description = description;
            Criteria = new List<CriterionDefinition>(criteria);
        }
    }

    public sealed class RubricDefinition
    {
        public string Key { get; set; }
        public string DisplayName { get; set; }
        public string Guidance { get; set; }
        public List<CategoryDefinition> Categories { get; set; }

        public RubricDefinition()
        {
            Categories = new List<CategoryDefinition>();
        }
    }

    public sealed class CriterionAnswer
    {
        public int Rating { get; set; }
        public string Evidence { get; set; }

        public CriterionAnswer()
        {
            Rating = -1;
            Evidence = "";
        }
    }

    public sealed class CommentEntry
    {
        public string Id { get; set; }
        public string ExactSelection { get; set; }
        public string SourceLocation { get; set; }
        public string Type { get; set; }
        public string Priority { get; set; }
        public string ReviewerDirection { get; set; }
        public string MechanicalCorrection { get; set; }
        public string Status { get; set; }
        public string RelatedCriterionKey { get; set; }
        public string CanonClassification { get; set; }
        public string CanonReference { get; set; }
        public string Severity { get; set; }
        public string ActivatedCapKey { get; set; }

        public CommentEntry()
        {
            Id = Guid.NewGuid().ToString("N");
            ExactSelection = "";
            SourceLocation = "";
            Type = "Comment";
            Priority = "P2 — Moderate";
            ReviewerDirection = "";
            MechanicalCorrection = "";
            Status = "Open";
            RelatedCriterionKey = "";
            CanonClassification = "Reasonable inference";
            CanonReference = "";
            Severity = "Moderate";
            ActivatedCapKey = "";
        }
    }

    public sealed class ReviewState
    {
        public int SchemaVersion { get; set; }
        public string Id { get; set; }
        public string ReviewType { get; set; }
        public string Title { get; set; }
        public string Author { get; set; }
        public string Reviewer { get; set; }
        public string ReviewDate { get; set; }
        public string ReviewStatus { get; set; }
        public string IntendedEffect { get; set; }
        public string SourcePath { get; set; }
        public string SourceHash { get; set; }
        public string SourceLastModifiedUtc { get; set; }
        public Dictionary<string, CriterionAnswer> Answers { get; set; }
        public Dictionary<string, bool> Caps { get; set; }
        public List<CommentEntry> Comments { get; set; }
        public string BestElements { get; set; }
        public string HighestPriorityRevisions { get; set; }
        public string NextMilestone { get; set; }
        public string OverallNote { get; set; }
        public string LastSavedUtc { get; set; }
        public string LastRecoveryUtc { get; set; }

        public ReviewState()
        {
            SchemaVersion = 2;
            Id = Guid.NewGuid().ToString("N");
            ReviewType = "Entry";
            Title = "";
            Author = "";
            Reviewer = "";
            ReviewDate = DateTime.Today.ToString("yyyy-MM-dd");
            ReviewStatus = "Official submission";
            IntendedEffect = "";
            SourcePath = "";
            SourceHash = "";
            SourceLastModifiedUtc = "";
            Answers = new Dictionary<string, CriterionAnswer>();
            Caps = new Dictionary<string, bool>();
            Comments = new List<CommentEntry>();
            BestElements = "";
            HighestPriorityRevisions = "";
            NextMilestone = "";
            OverallNote = "";
            LastSavedUtc = "";
            LastRecoveryUtc = "";
        }
    }

    public sealed class CategoryScore
    {
        public CategoryDefinition Definition { get; set; }
        public double Score { get; set; }
        public int RatedCount { get; set; }
        public int CriterionCount { get; set; }
        public double Percentage { get; set; }
    }

    public sealed class ScoreResult
    {
        public List<CategoryScore> Categories { get; set; }
        public double RawTotal { get; set; }
        public int RoundedTotal { get; set; }
        public double AverageRating { get; set; }
        public int RatedCriteria { get; set; }
        public int TotalCriteria { get; set; }
        public bool Complete { get; set; }
        public string BaseTier { get; set; }
        public string FinalTier { get; set; }
        public string Verdict { get; set; }
        public List<string> AppliedRules { get; set; }
        public List<string> EvidenceWarnings { get; set; }

        public ScoreResult()
        {
            Categories = new List<CategoryScore>();
            AppliedRules = new List<string>();
            EvidenceWarnings = new List<string>();
        }
    }

    public sealed class CapDefinition
    {
        public string Key { get; set; }
        public string Label { get; set; }
        public string Description { get; set; }
        public string MaximumTier { get; set; }
        public bool Ineligible { get; set; }

        public CapDefinition(string key, string label, string description, string maximumTier, bool ineligible)
        {
            Key = key;
            Label = label;
            Description = description;
            MaximumTier = maximumTier;
            Ineligible = ineligible;
        }
    }
}
