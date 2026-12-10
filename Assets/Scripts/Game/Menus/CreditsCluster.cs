using RiseAndSwine.Localization;
using TMPro;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class CreditsCluster : MonoBehaviour
	{
		// The shadow is pushed back along the z axis so the label is drawn over it.
		private const float ShadowDepthOffset = 0.1f;

		// Character size the credits text prefab's font size was converted at;
		// a cluster scales the font size by its own character size over this.
		private const float PrefabCharacterSize = 0.13f;

		// Default character size of a cluster.
		private const float DefaultCharacterSize = 0.1f;

		// The shadow sits this far right of and below its label.
		private const float ShadowShift = 0.1f;

		// Labels longer than this get a shortened object name. The original keeps
		// one character fewer than the limit.
		private const int MaxObjectNameLength = 10;

		private const int ShortenedObjectNameLength = 9;

		public float CreateCreditsCluster(Vector3 offset)
		{
			CreateCreditsLine(clusterLabelId, offset, true);
			float lineY = offset.y;
			foreach (string textContent in names)
			{
				lineY -= 1f;
				CreateCreditsLine(textContent, new Vector3(0f, lineY, 0f), false);
			}
			return lineY - 0.5f;
		}

		private void Start()
		{
		}

		private void CreateCreditsLine(string textContent, Vector3 offset, bool localize)
		{
			GameObject mainObject = Instantiate<GameObject>(creditsTextPrefab);
			mainObject.transform.parent = transform;
			mainObject.transform.Translate(offset);
			TMP_Text mainLabel = mainObject.GetComponent<TMP_Text>();
			mainLabel.text = textContent;
			GameObject shadowObject = Instantiate<GameObject>(creditsTextPrefab);
			shadowObject.transform.parent = transform;
			TMP_Text shadowLabel = shadowObject.GetComponent<TMP_Text>();
			shadowLabel.text = textContent;
			shadowObject.transform.Translate(offset + shadowOffset);
			// Use the shadow preset's colour with this label's font atlas.
			if (dropShadowMaterial != null)
			{
				Color shadowColor = dropShadowMaterial.GetColor(ShaderUtilities.ID_FaceColor);
				Material material = new Material(shadowLabel.font.material);
				material.SetColor(ShaderUtilities.ID_FaceColor, shadowColor);
				shadowLabel.fontSharedMaterial = material;
			}
			shadowObject.transform.localPosition += Vector3.forward * ShadowDepthOffset;
			if (localize)
			{
				mainObject.gameObject.AddComponent<TextMeshLocale>();
				// The prefab's converted size is the 0.13 cluster size; the cluster
				// picks smaller sizes for the role lines.
				float fontScale = characterSize / PrefabCharacterSize;
				mainLabel.fontSize *= fontScale;
				shadowLabel.fontSize = mainLabel.fontSize;
				shadowObject.gameObject.AddComponent<TextMeshLocale>();
			}
			else
			{
				float fontScale = characterSize / PrefabCharacterSize;
				mainLabel.fontSize *= fontScale;
				shadowLabel.fontSize = mainLabel.fontSize;
			}
			if (textContent.Length > MaxObjectNameLength)
			{
				mainObject.name = textContent.Substring(0, ShortenedObjectNameLength);
				shadowObject.name = textContent.Substring(0, ShortenedObjectNameLength) + "(shadow)";
			}
			else
			{
				mainObject.name = textContent;
				shadowObject.name = textContent + "(shadow)";
			}
		}

		[SerializeField]
		private string clusterLabelId = "localization_id_not_defined";

		[SerializeField]
		private string[] names = new string[0];

		[SerializeField]
		private GameObject creditsTextPrefab;

		[SerializeField]
		private Material dropShadowMaterial;

		[SerializeField]
		private float characterSize = DefaultCharacterSize;

		private readonly Vector3 shadowOffset = new Vector3(ShadowShift, -ShadowShift, 0f);
	}
}
