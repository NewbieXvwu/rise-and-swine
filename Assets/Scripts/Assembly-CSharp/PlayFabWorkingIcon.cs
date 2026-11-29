using UnityEngine;

// Uploads are gone, so the cloud-save spinner stays hidden. The component is
// kept because cloudsaveicon.prefab and MainMenu.unity reference this script.
public class PlayFabWorkingIcon : MonoBehaviour
{
	private void Awake()
	{
		this.renderers = base.GetComponentsInChildren<MeshRenderer>();
		this.Show(false);
		UnityEngine.Object.DontDestroyOnLoad(base.gameObject);
	}

	private void Show(bool show = true)
	{
		if (this.renderers == null || this.renderers.Length <= 0)
		{
			return;
		}
		for (int i = 0; i < this.renderers.Length; i++)
		{
			if (this.renderers[i] != null)
			{
				this.renderers[i].enabled = show;
			}
		}
	}

	// Serialized by cloudsaveicon.prefab and MainMenu.unity. The spinner no
	// longer runs because uploads are gone, but the fields must stay so those
	// assets keep their serialized data.
	[SerializeField]
	private Transform spinner;

	[SerializeField]
	private AnimationCurve spinningSpeed;

	[SerializeField]
	private float speedMultiplier = 720f;

	private MeshRenderer[] renderers;
}
