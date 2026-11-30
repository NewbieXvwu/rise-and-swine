using UnityEngine;
using UnityEngine.UIElements;

// Draws the HUD's blueprint texture as a screen overlay. The old version
// corrected the aspect of a legacy GUITexture; this one reproduces the same
// rectangle with UI Toolkit: the texture's native pixel size, widened by the
// object's horizontal scale in screen widths (as the IMGUI replacement did),
// centred on the object's normalised screen position. The panel is kept at one
// UI unit per screen pixel, so 4:3, 16:9 and Retina resolutions give the same
// result as the old GUI rect.
public class GUITextureAspectFix : MonoBehaviour
{
	private const int SortingOrder = 700;

	[SerializeField]
	private Texture texture;

	private UIDocument document;

	private Image image;

	public Texture Texture
	{
		get
		{
			return this.texture;
		}
		set
		{
			this.texture = value;
			this.ApplyTexture();
		}
	}

	private void Awake()
	{
		this.EnsureOverlay();
	}

	private void LateUpdate()
	{
		if (this.image == null || this.image.image == null)
		{
			return;
		}
		float screenWidth = Screen.width;
		float screenHeight = Screen.height;
		if (screenWidth <= 0f || screenHeight <= 0f)
		{
			RuntimeUi.SetVisible(this.image, false);
			return;
		}
		Vector3 position = base.transform.position;
		Vector3 scale = base.transform.localScale;
		float width = this.texture.width + scale.x * screenWidth;
		float height = (this.texture.width > 0) ? (width * this.texture.height / this.texture.width) : 0f;
		if (width <= 0f || height <= 0f)
		{
			RuntimeUi.SetVisible(this.image, false);
			return;
		}
		this.image.style.left = position.x * screenWidth - width * 0.5f;
		this.image.style.top = (1f - position.y) * screenHeight - height * 0.5f;
		this.image.style.width = width;
		this.image.style.height = height;
		RuntimeUi.SetVisible(this.image, true);
	}

	private void EnsureOverlay()
	{
		if (this.document != null)
		{
			return;
		}
		this.document = RuntimeUi.CreateDocument(base.gameObject, SortingOrder);
		// GUI coordinates were screen pixels; one UI unit per pixel keeps the
		// blueprint the same size on Retina displays.
		this.document.panelSettings.scale = 1f;
		this.image = new Image();
		this.image.pickingMode = PickingMode.Ignore;
		this.image.scaleMode = ScaleMode.ScaleToFit;
		this.image.style.position = Position.Absolute;
		RuntimeUi.SetVisible(this.image, false);
		this.document.rootVisualElement.Add(this.image);
		this.ApplyTexture();
	}

	private void ApplyTexture()
	{
		if (this.image == null)
		{
			return;
		}
		Texture2D texture2D = this.texture as Texture2D;
		if (this.texture != null && texture2D == null)
		{
			Debug.LogError("GUITextureAspectFix needs a Texture2D, but " + this.texture.name + " is not one.");
		}
		this.image.image = texture2D;
		RuntimeUi.SetVisible(this.image, texture2D != null);
	}
}
