using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

// Teacher evaluation grid. Its content (criteria, level descriptors, scoring guide, observations)
// is in StreamingAssets/evaluation_rubric.json, so it can be changed without touching the code.
[Serializable]
public class EvaluationRubric
{
    [Serializable] public class Criterion { public string id; public string name; public List<string> levels = new List<string>(); }
    [Serializable] public class Section { public string id; public string title; public List<Criterion> criteria = new List<Criterion>(); }
    [Serializable] public class GuideBand { public int minTotal; public string text; }
    [Serializable] public class Observation { public string id; public string text; }

    public string rubricId;
    public int version;
    public string title;
    public int minScore;
    public int maxScore;
    public List<string> levelLabels = new List<string>();      // Excellent, Good, Satisfactory, Needs improvement
    public string zeroLabel;                                   // score 0: the criterion was not demonstrated
    public string zeroDescriptor;
    public List<Section> sections = new List<Section>();
    public List<GuideBand> scoringGuide = new List<GuideBand>();
    public List<Observation> observations = new List<Observation>();

    // Returns null when the file is missing: grading is then unavailable (no criteria are invented).
    public static EvaluationRubric Load()
    {
        string path = Path.Combine(Application.streamingAssetsPath, "evaluation_rubric.json");
        if (!File.Exists(path))
        {
            Debug.LogError("[EVALUATION] The evaluation grid was not found: " + path);
            return null;
        }
        EvaluationRubric rubric = JsonUtility.FromJson<EvaluationRubric>(File.ReadAllText(path));
        rubric.scoringGuide.Sort((a, b) => b.minTotal.CompareTo(a.minTotal)); // highest band first
        return rubric;
    }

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

    // Score -> level: 5 = Excellent, 4 = Good, 3 = Satisfactory, 2 and 1 = Needs improvement (0: see zeroLabel).
    public int LevelIndex(int score) => Math.Max(0, Math.Min(levelLabels.Count - 1, maxScore - score));

    public string LevelLabel(int score) => score <= 0 ? zeroLabel : levelLabels[LevelIndex(score)];

    public string LevelDescriptor(Criterion criterion, int score) => score <= 0 ? zeroDescriptor : criterion.levels[LevelIndex(score)];

    // Text of the scoring guide for a total.
    public string GuideText(int total)
    {
        foreach (GuideBand band in scoringGuide)
            if (total >= band.minTotal)
                return band.text;
        return "";
    }
}
