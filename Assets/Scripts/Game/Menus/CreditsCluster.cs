using RiseAndSwine.Localization;
using TMPro;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class CreditsCluster : MonoBehaviour
	{
		public float CreateCreditsCluster(Vector3 offset)
		{
			CreateCreditsLine(clusterLabelId, offset, true);
			float num = offset.y;
			foreach (string textContent in names)
			{
				num -= 1f;
				CreateCreditsLine(textContent, new Vector3(0f, num, 0f), false);
			}
			return num - 0.5f;
		}

		private void Start()
		{
		}

		private void CreateCreditsLine(string textContent, Vector3 offset, bool localize)
		{
			GameObject gameObject = Instantiate<GameObject>(creditsTextPrefab);
			gameObject.transform.parent = transform;
			gameObject.transform.Translate(offset);
			TMP_Text main = gameObject.GetComponent<TMP_Text>();
			main.text = textContent;
			GameObject gameObject2 = Instantiate<GameObject>(creditsTextPrefab);
			gameObject2.transform.parent = transform;
			TMP_Text shadow = gameObject2.GetComponent<TMP_Text>();
			shadow.text = textContent;
			gameObject2.transform.Translate(offset + shadowOffset);
			// Use the shadow preset's colour with this label's font atlas.
			if (dropShadowMaterial != null)
			{
				Color shadowColor = dropShadowMaterial.GetColor(ShaderUtilities.ID_FaceColor);
				Material material = new Material(shadow.font.material);
				material.SetColor(ShaderUtilities.ID_FaceColor, shadowColor);
				shadow.fontSharedMaterial = material;
			}
			gameObject2.transform.localPosition += Vector3.forward * 0.1f;
			if (localize)
			{
				gameObject.gameObject.AddComponent<TextMeshLocale>();
				// The prefab's converted size is the 0.13 cluster size; the cluster
				// picks smaller sizes for the role lines.
				float scale = characterSize / 0.13f;
				main.fontSize *= scale;
				shadow.fontSize = main.fontSize;
				gameObject2.gameObject.AddComponent<TextMeshLocale>();
			}
			else
			{
				float scale = characterSize / 0.13f;
				main.fontSize *= scale;
				shadow.fontSize = main.fontSize;
			}
			if (textContent.Length > 10)
			{
				gameObject.name = textContent.Substring(0, 9);
				gameObject2.name = textContent.Substring(0, 9) + "(shadow)";
			}
			else
			{
				gameObject.name = textContent;
				gameObject2.name = textContent + "(shadow)";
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
		private float characterSize = 0.1f;

		private readonly Vector3 shadowOffset = new Vector3(0.1f, -0.1f, 0f);
	}
}
