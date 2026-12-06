using System.Collections;
using UnityEngine;

namespace RiseAndSwine.Ui
{
	public class TimedHide : MonoBehaviour
	{
		public void Show()
		{
			GetComponent<Renderer>().enabled = true;
			StartCoroutine(HideCountdown());
		}

		private void Start()
		{
			StartCoroutine(HideCountdown());
		}

		private IEnumerator HideCountdown()
		{
			yield return new WaitForSeconds(lifeTime);
			GetComponent<Renderer>().enabled = false;
			yield break;
		}

		[SerializeField]
		private float lifeTime = 1f;
	}
}
