using System.Collections.Concurrent;
using UnityEngine;

// Copie le son du jeu (la voix du recruteur, etc.) pour l'enregistrement de la vidéo.
// Pas besoin de l'ajouter à la main : EntrevueController le met tout seul
// sur l'objet qui a l'AudioListener.
public class CaptureAudioJeu : MonoBehaviour
{
    // Blocs de son (16 bits) reçus du jeu, lus par EnregistreurVideo
    public readonly ConcurrentQueue<short[]> Blocs = new ConcurrentQueue<short[]>();
    public volatile int Canaux = 2;

    private volatile bool actif;

    public void Demarrer()
    {
        short[] vide;
        while (Blocs.TryDequeue(out vide)) { }
        actif = true;
    }

    public void Arreter()
    {
        actif = false;
    }

    // Unity appelle cette méthode avec le son final du jeu (thread audio)
    private void OnAudioFilterRead(float[] data, int channels)
    {
        if (!actif) return;

        Canaux = channels;

        short[] bloc = new short[data.Length];
        for (int i = 0; i < data.Length; i++)
            bloc[i] = (short)(Mathf.Clamp(data[i], -1f, 1f) * 32767f);

        Blocs.Enqueue(bloc);
    }
}