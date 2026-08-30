using System;
using System.Collections.Generic;

namespace CHCReviewStudio
{
    public static class ScoringEngine
    {
        private static readonly string[] TierOrder = { "S", "A", "B", "C", "D", "E", "F" };

        public static string AnswerKey(string rubricKey, CategoryDefinition category, CriterionDefinition criterion)
        {
            return rubricKey + "|" + category.Number.ToString() + "|" + criterion.Name;
        }

        public static CriterionAnswer GetAnswer(ReviewState state, RubricDefinition rubric, CategoryDefinition category, CriterionDefinition criterion)
        {
            string key = AnswerKey(rubric.Key, category, criterion);
            CriterionAnswer answer;
            if (!state.Answers.TryGetValue(key, out answer) || answer == null)
            {
                answer = new CriterionAnswer();
                state.Answers[key] = answer;
            }
            return answer;
        }

        public static ScoreResult Calculate(ReviewState state, RubricDefinition rubric)
        {
            ScoreResult result = new ScoreResult();
            double ratingTotal = 0;

            foreach (CategoryDefinition category in rubric.Categories)
            {
                int ratingSum = 0;
                int rated = 0;
                foreach (CriterionDefinition criterion in category.Criteria)
                {
                    CriterionAnswer answer = GetAnswer(state, rubric, category, criterion);
                    if (answer.Rating >= 0 && answer.Rating <= 4)
                    {
                        rated++;
                        ratingSum += answer.Rating;
                        ratingTotal += answer.Rating;
                        if ((answer.Rating <= 1 || answer.Rating == 4) && String.IsNullOrWhiteSpace(answer.Evidence))
                        {
                            result.EvidenceWarnings.Add(category.Name + " — " + criterion.Name +
                                (answer.Rating == 4 ? ": a rating of 4 needs a concrete strength or example." : ": a rating of 0 or 1 needs a concise problem note."));
                        }
                    }
                }

                int possible = category.Criteria.Count * 4;
                double categoryScore = possible == 0 ? 0 : ((double)ratingSum / possible) * category.Weight;
                double percentage = possible == 0 ? 0 : ((double)ratingSum / possible) * 100.0;
                CategoryScore score = new CategoryScore();
                score.Definition = category;
                score.Score = Math.Round(categoryScore, 1, MidpointRounding.AwayFromZero);
                score.RatedCount = rated;
                score.CriterionCount = category.Criteria.Count;
                score.Percentage = percentage;
                result.Categories.Add(score);
                result.RawTotal += categoryScore;
                result.RatedCriteria += rated;
                result.TotalCriteria += category.Criteria.Count;
            }

            result.RawTotal = Math.Round(result.RawTotal, 1, MidpointRounding.AwayFromZero);
            result.RoundedTotal = (int)Math.Round(result.RawTotal, 0, MidpointRounding.AwayFromZero);
            result.AverageRating = result.RatedCriteria == 0 ? 0 : Math.Round(ratingTotal / result.RatedCriteria, 2, MidpointRounding.AwayFromZero);
            result.Complete = result.RatedCriteria == result.TotalCriteria;
            result.BaseTier = TierForScore(result.RoundedTotal);
            result.FinalTier = result.Complete ? result.BaseTier : "INCOMPLETE";

            if (result.Complete)
            {
                ApplySafeguards(state, rubric, result);
                ApplyCaps(state, result);
            }

            result.Verdict = VerdictForTier(result.FinalTier);
            return result;
        }

        private static void ApplySafeguards(ReviewState state, RubricDefinition rubric, ScoreResult result)
        {
            if (result.FinalTier == "S")
            {
                bool lowEssential = false;
                foreach (CategoryDefinition category in rubric.Categories)
                {
                    foreach (CriterionDefinition criterion in category.Criteria)
                    {
                        CriterionAnswer answer = GetAnswer(state, rubric, category, criterion);
                        if (answer.Rating <= 1)
                        {
                            lowEssential = true;
                            break;
                        }
                    }
                    if (lowEssential) break;
                }

                bool categoryBelow75 = false;
                foreach (CategoryScore score in result.Categories)
                {
                    if (score.Percentage < 75.0) { categoryBelow75 = true; break; }
                }

                if (lowEssential || categoryBelow75)
                {
                    result.FinalTier = "A";
                    result.AppliedRules.Add("S safeguard: S requires no criterion rated 0 or 1 and no category below 75%.");
                }
            }

            if (result.FinalTier == "A")
            {
                bool categoryBelow60 = false;
                foreach (CategoryScore score in result.Categories)
                {
                    if (score.Percentage < 60.0) { categoryBelow60 = true; break; }
                }
                if (categoryBelow60)
                {
                    result.FinalTier = "B";
                    result.AppliedRules.Add("A safeguard: A requires no category below 60%.");
                }
            }
        }

        private static void ApplyCaps(ReviewState state, ScoreResult result)
        {
            foreach (CapDefinition cap in RubricData.Caps())
            {
                bool active;
                if (!state.Caps.TryGetValue(cap.Key, out active) || !active) continue;

                if (cap.Ineligible)
                {
                    result.FinalTier = "NOT ELIGIBLE";
                    result.AppliedRules.Add(cap.Label + ": no official tier is assigned.");
                    return;
                }

                string before = result.FinalTier;
                result.FinalTier = WorseTier(result.FinalTier, cap.MaximumTier);
                if (before != result.FinalTier)
                {
                    result.AppliedRules.Add(cap.Label + ": maximum tier " + cap.MaximumTier + " until resolved.");
                }
                else
                {
                    result.AppliedRules.Add(cap.Label + " is active; its maximum tier is " + cap.MaximumTier + ".");
                }
            }
        }

        public static string TierForScore(int score)
        {
            if (score >= 95) return "S";
            if (score >= 88) return "A";
            if (score >= 78) return "B";
            if (score >= 68) return "C";
            if (score >= 55) return "D";
            if (score >= 40) return "E";
            return "F";
        }

        public static string VerdictForTier(string tier)
        {
            switch (tier)
            {
                case "S": return "READY — publication-ready after final human proofreading.";
                case "A": return "MINOR REVISION — sound concept and execution with localized corrections.";
                case "B": return "TARGETED REVISION — worthwhile, but several criteria need development.";
                case "C": return "SUBSTANTIAL REVISION — the core works, but mechanics, evidence, or continuity remain incomplete.";
                case "D": return "MAJOR REVISION — significant structural or conceptual problems obscure the strengths.";
                case "E": return "CONCEPT REWORK — the draft needs a clearer CHC purpose, stronger rules, or differentiation.";
                case "F": return "FUNDAMENTALLY UNSUITABLE — the current premise is incomplete or fails essential CHC requirements.";
                case "NOT ELIGIBLE": return "NOT ELIGIBLE — no official tier can be assigned in the current state.";
                default: return "FINISH SCORING — the score is provisional until every criterion is rated.";
            }
        }

        private static string WorseTier(string a, string b)
        {
            int ai = TierIndex(a);
            int bi = TierIndex(b);
            return ai >= bi ? a : b;
        }

        private static int TierIndex(string tier)
        {
            for (int i = 0; i < TierOrder.Length; i++)
            {
                if (TierOrder[i] == tier) return i;
            }
            return TierOrder.Length;
        }
    }
}
