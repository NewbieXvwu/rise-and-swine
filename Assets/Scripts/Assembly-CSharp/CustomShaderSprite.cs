using UnityEngine;

public class CustomShaderSprite : MonoBehaviour
{
	public void SetSprite(GameObject sprite)
	{
		if (currentSprite != null)
		{
			UnityEngine.Object.Destroy(currentSprite);
		}
		currentSprite = UnityEngine.Object.Instantiate<GameObject>(sprite);
		currentSprite.transform.parent = base.transform;
		currentSprite.transform.localPosition = Vector3.zero;
		currentSprite.transform.localRotation = Quaternion.identity;
		currentSprite.transform.localScale = Vector3.one;
		LayerHelper.SetLayer(currentSprite, base.gameObject.layer, true);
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
			UnityEngine.Object.Destroy(currentSprite);
		}
	}

	[SerializeField]
	private Shader m_shader;

	[SerializeField]
	private Color m_shaderColor;

	private GameObject currentSprite;
}
