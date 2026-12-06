using RiseAndSwine.Core;
using RiseAndSwine.Ui;
using UnityEngine;
using Sprite = RiseAndSwine.Ui.Sprite;

namespace RiseAndSwine.Presentation
{
	public class CustomShaderSprite : MonoBehaviour
	{
		public void SetSprite(GameObject sprite)
		{
			if (currentSprite != null)
			{
				Destroy(currentSprite);
			}
			currentSprite = Instantiate<GameObject>(sprite);
			currentSprite.transform.parent = transform;
			currentSprite.transform.localPosition = Vector3.zero;
			currentSprite.transform.localRotation = Quaternion.identity;
			currentSprite.transform.localScale = Vector3.one;
			LayerHelper.SetLayer(currentSprite, gameObject.layer, true);
			LayerHelper.SetOrderInLayer(currentSprite, 1, true);
			LayerHelper.SetSortingLayer(currentSprite, "Default", true);
			Sprite[] componentsInChildren = currentSprite.GetComponentsInChildren<Sprite>();
			for (int i = 0; i < componentsInChildren.Length; i++)
			{
				Renderer component = componentsInChildren[i].gameObject.GetComponent<Renderer>();
				Material material = component.material;
				material.shader = m_shader;
				material.color = m_shaderColor;
				component.sharedMaterial = material;
			}
		}

		public void ClearSprite()
		{
			if (currentSprite)
			{
				Destroy(currentSprite);
			}
		}

		[SerializeField]
		private Shader m_shader;

		[SerializeField]
		private Color m_shaderColor;

		private GameObject currentSprite;
	}
}
