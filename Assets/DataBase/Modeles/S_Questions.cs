using System;

[Serializable]
public class S_Questions
{
    public int IdQuestion { get; set; }
    public string Texte { get; set; }
    public int Ordre { get; set; }
    public int IdQuestionnaire { get; set; }
    public string TypeQuestion { get; set; } = "Principale";
}