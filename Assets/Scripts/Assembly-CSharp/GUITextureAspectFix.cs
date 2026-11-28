using UnityEngine;

public class GUITextureAspectFix : MonoBehaviour
{
    [SerializeField] private Texture texture;

    public Texture Texture
    {
        get { return texture; }
        set { texture = value; }
    }

    private void OnGUI()
    {
        if (texture == null || Event.current.type != EventType.Repaint)
            return;

        Vector3 position = transform.position;
        Vector3 scale = transform.localScale;
        float width = texture.width + scale.x * Screen.width;
        float height = width * texture.height / texture.width;
        var rect = new Rect(position.x * Screen.width - width * 0.5f,
            (1f - position.y) * Screen.height - height * 0.5f, width, height);
        GUI.DrawTexture(rect, texture, ScaleMode.ScaleToFit);
    }
}
