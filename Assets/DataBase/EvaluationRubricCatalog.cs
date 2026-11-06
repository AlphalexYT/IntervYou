using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

/// <summary>
/// Teacher evaluation grid (criteria, level descriptors, scoring guide, observation checklist).
/// The business content lives in StreamingAssets/evaluation_rubric.json, not in code.
/// </summary>
[Serializable]
public sealed class EvaluationRubric
{
    [Serializable]
    public sealed class Criterion
    {
        public string id;
        public string name;
        public List<string> levels = new List<string>();   // descriptors: Excellent, Good, Satisfactory, Needs improvement
    }

    [Serializable]
    public sealed class Section
    {
        public string id;
        public string title;
        public List<Criterion> criteria = new List<Criterion>();
    }

    [Serializable]
    public sealed class GuideBand
    {
        public int minTotal;
        public string text;
    }

    [Serializable]
    public sealed class Observation
    {
        public string id;
        public string text;
    }

    public string rubricId;
    public int version;
    public string title;
    public int minScore;
    public int maxScore;
    public List<string> levelLabels = new List<string>();
    public List<Section> sections = new List<Section>();
    public List<GuideBand> scoringGuide = new List<GuideBand>();
    public List<Observation> observations = new List<Observation>();

    public int CriterionCount
    {
        get
        {
            int count = 0;
            foreach (Section section in sections)
                count += section.criteria.Count;
            return count;
        }
    }

    public int MaxTotal => CriterionCount * maxScore;

    public int SectionMax(Section section) => section.criteria.Count * maxScore;

    // Level index for a score: 5 -> 0 (Excellent), 4 -> 1 (Good), 3 -> 2 (Satisfactory), 2 and 1 -> 3 (Needs improvement).
    public int LevelIndex(int score)
    {
        int index = maxScore - score;
        return Math.Max(0, Math.Min(levelLabels.Count - 1, index));
    }

    public string LevelLabel(int score) => levelLabels[LevelIndex(score)];

    public string LevelDescriptor(Criterion criterion, int score) => criterion.levels[LevelIndex(score)];

    public string GuideText(int total)
    {
        foreach (GuideBand band in scoringGuide)
            if (total >= band.minTotal)
                return band.text;
        return string.Empty;
    }
}

public static class EvaluationRubricCatalog
{
    public const string FileName = "evaluation_rubric.json";

    public static string FilePath => Path.Combine(Application.streamingAssetsPath, FileName);

    /// <summary>
    /// Loads and validates the grid. Returns false (with an explanation) when the file is missing or invalid;
    /// grading must then be unavailable instead of using invented criteria.
    /// </summary>
    public static bool TryLoad(out EvaluationRubric rubric, out string error)
    {
        return TryLoad(FilePath, out rubric, out error);
    }

    public static bool TryLoad(string path, out EvaluationRubric rubric, out string error)
    {
        rubric = null;
        error = null;
        try
        {
            if (!File.Exists(path))
            {
                error = "The evaluation grid was not found at " + path + ".";
                return false;
            }

            EvaluationRubric file = JsonUtility.FromJson<EvaluationRubric>(File.ReadAllText(path));
            error = Validate(file);
            if (error != null)
            {
                error = "The evaluation grid " + path + " is invalid: " + error;
                return false;
            }

            file.scoringGuide.Sort((left, right) => right.minTotal.CompareTo(left.minTotal));
            rubric = file;
            return true;
        }
        catch (Exception exception)
        {
            error = "The evaluation grid " + path + " could not be read: " + exception.Message;
            return false;
        }
    }

    private static string Validate(EvaluationRubric rubric)
    {
        if (rubric == null || string.IsNullOrWhiteSpace(rubric.rubricId) || rubric.version <= 0)
            return "missing rubricId or version.";
        if (rubric.minScore < 0 || rubric.maxScore <= rubric.minScore)
            return "invalid score range.";
        if (rubric.levelLabels == null || rubric.levelLabels.Count == 0)
            return "no level labels.";
        if (rubric.sections == null || rubric.sections.Count == 0)
            return "no section.";

        HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (EvaluationRubric.Section section in rubric.sections)
        {
            if (section == null || string.IsNullOrWhiteSpace(section.title) || section.criteria == null || section.criteria.Count == 0)
                return "a section has no title or no criterion.";
            foreach (EvaluationRubric.Criterion criterion in section.criteria)
            {
                if (criterion == null || string.IsNullOrWhiteSpace(criterion.id) || string.IsNullOrWhiteSpace(criterion.name))
                    return "a criterion has no id or name.";
                if (!ids.Add(criterion.id))
                    return "duplicate criterion id '" + criterion.id + "'.";
                if (criterion.levels == null || criterion.levels.Count != rubric.levelLabels.Count)
                    return "criterion '" + criterion.id + "' must describe every level.";
            }
        }

        if (rubric.scoringGuide == null)
            rubric.scoringGuide = new List<EvaluationRubric.GuideBand>();
        if (rubric.observations == null)
            rubric.observations = new List<EvaluationRubric.Observation>();
        HashSet<string> observationIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (EvaluationRubric.Observation observation in rubric.observations)
            if (observation == null || string.IsNullOrWhiteSpace(observation.id) || !observationIds.Add(observation.id))
                return "an observation has no id or a duplicate id.";
        return null;
    }
}
