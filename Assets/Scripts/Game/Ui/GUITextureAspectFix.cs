using UnityEngine;
using UnityEngine.UIElements;

namespace RiseAndSwine.Ui
{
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
				return texture;
			}
			set
			{
				texture = value;
				ApplyTexture();
			}
		}

		private void Awake()
		{
			EnsureOverlay();
		}

		private void LateUpdate()
		{
			if (image == null || image.image == null)
			{
				return;
			}
			float screenWidth = Screen.width;
			float screenHeight = Screen.height;
			if (screenWidth <= 0f || screenHeight <= 0f)
			{
				RuntimeUi.SetVisible(image, false);
				return;
			}
			Vector3 position = transform.position;
			Vector3 scale = transform.localScale;
			float width = texture.width + scale.x * screenWidth;
			float height = (texture.width > 0) ? (width * texture.height / texture.width) : 0f;
			if (width <= 0f || height <= 0f)
			{
				RuntimeUi.SetVisible(image, false);
				return;
			}
			image.style.left = position.x * screenWidth - width * 0.5f;
			image.style.top = (1f - position.y) * screenHeight - height * 0.5f;
			image.style.width = width;
			image.style.height = height;
			RuntimeUi.SetVisible(image, true);
		}

		private void EnsureOverlay()
		{
			if (document != null)
			{
				return;
			}
			document = RuntimeUi.CreateDocument(gameObject, SortingOrder);
			// GUI coordinates were screen pixels; one UI unit per pixel keeps the
			// blueprint the same size on Retina displays.
			document.panelSettings.scale = 1f;
			image = new Image();
			image.pickingMode = PickingMode.Ignore;
			image.scaleMode = ScaleMode.ScaleToFit;
			image.style.position = Position.Absolute;
			RuntimeUi.SetVisible(image, false);
			document.rootVisualElement.Add(image);
			ApplyTexture();
		}

		private void ApplyTexture()
		{
			if (image == null)
			{
				return;
			}
			Texture2D texture2D = texture as Texture2D;
			if (texture != null && texture2D == null)
			{
				Debug.LogError("GUITextureAspectFix needs a Texture2D, but " + texture.name + " is not one.");
			}
			image.image = texture2D;
			RuntimeUi.SetVisible(image, texture2D != null);
		}
	}
}
