using System.Diagnostics;
using UnityEngine;

public class FPSCounter : MonoBehaviour
{
    private readonly Stopwatch stopwatch = new Stopwatch();
    private int frames;
    private string fps = string.Empty;
    private GUIStyle labelStyle;

    private void Awake()
    {
        DontDestroyOnLoad(gameObject);
        stopwatch.Start();
    }

    private void Update()
    {
        frames++;
        double elapsed = stopwatch.Elapsed.TotalSeconds;
        if (elapsed < 0.5)
            return;

        fps = (frames / elapsed).ToString("f2");
        frames = 0;
        stopwatch.Restart();
    }

    private void OnGUI()
    {
        if (labelStyle == null)
        {
            labelStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.LowerLeft,
                fontSize = 13,
                normal = { textColor = Color.white }
            };
        }

        GUI.Label(new Rect(0, Screen.height - 20, 100, 20), fps, labelStyle);
    }
}
