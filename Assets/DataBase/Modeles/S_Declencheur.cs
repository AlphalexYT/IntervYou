using System;

[Serializable]
public class S_Declencheur
{
    public int IdDeclencheur { get; set; }
    public string MotCle { get; set; }
    public int Points { get; set; }
    public int IdQuestionSource { get; set; }
    public int? IdQuestionDestination { get; set; }
    public string TexteQuestionDestination { get; set; }
}