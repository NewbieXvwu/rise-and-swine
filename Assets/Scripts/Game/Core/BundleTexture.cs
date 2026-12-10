using UnityEngine;

namespace RiseAndSwine.Core
{
	/// <summary>Puts a texture from an AssetBundle on one material of a renderer when the game starts, so the texture does not have to ship in the player.</summary>
	[ExecuteInEditMode]
	public class BundleTexture : MonoBehaviour
	{
		private void Awake()
		{
			if (targetRenderer == null || targetMaterialIndex < 0 || targetMaterialIndex >= targetRenderer.sharedMaterials.Length || targetRenderer.sharedMaterials[targetMaterialIndex] == null)
			{
				return;
			}
			if (!Application.isPlaying)
			{
				return;
			}
			Material material = targetRenderer.sharedMaterials[targetMaterialIndex];
			if (material == null)
			{
				return;
			}
			Texture2D texture2D = bundleObject.LoadValue<Texture2D>();
			if (texture2D != null)
			{
				material.mainTexture = texture2D;
			}
		}

		[SerializeField]
		private BundleDataObject bundleObject;

		[SerializeField]
		private Renderer targetRenderer;

		[SerializeField]
		private int targetMaterialIndex;
	}
}
