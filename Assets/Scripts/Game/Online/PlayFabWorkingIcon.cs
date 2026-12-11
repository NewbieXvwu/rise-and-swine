using UnityEngine;

namespace RiseAndSwine.Online
{
	// Uploads are gone, so the cloud-save spinner stays hidden. The component is
	// kept because cloudsaveicon.prefab and MainMenu.unity reference this script.
	public class PlayFabWorkingIcon : MonoBehaviour
	{
		// Degrees per second the icon spins.
		private const float DefaultSpinSpeed = 720f;

		private void Awake()
		{
			renderers = GetComponentsInChildren<MeshRenderer>();
			Show(false);
			DontDestroyOnLoad(gameObject);
		}

		private void Show(bool show = true)
		{
			if (renderers == null || renderers.Length <= 0)
			{
				return;
			}
			for (int i = 0; i < renderers.Length; i++)
			{
				if (renderers[i] != null)
				{
					renderers[i].enabled = show;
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
		private float speedMultiplier = DefaultSpinSpeed;

		private MeshRenderer[] renderers;
	}
}
