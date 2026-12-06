using RiseAndSwine.Core;
using TMPro;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class PausePage : MonoBehaviour
	{
		private void OnEnable()
		{
			m_levelNumber = transform.Find("LevelNumber").GetComponent<TextMeshPro>();
			string currentLevelIdentifier = Singleton<GameManager>.Instance.CurrentLevelIdentifier;
			m_levelNumber.text = currentLevelIdentifier;
		}

		private TextMeshPro m_levelNumber;
	}
}
