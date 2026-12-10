using UnityEngine;

namespace RiseAndSwine.Core
{
	/// <summary>Shows or hides a set of cheat objects together, starting from the serialized state.</summary>
	public class CheatsToggle : MonoBehaviour
	{
		private void Start()
		{
			toggleState = startState;
			for (int i = 0; i < cheats.Length; i++)
			{
				cheats[i].SetActive(startState);
			}
		}

		public void Toggle()
		{
			toggleState = !toggleState;
			for (int i = 0; i < cheats.Length; i++)
			{
				cheats[i].SetActive(toggleState);
			}
		}

		[SerializeField]
		private bool startState;

		[SerializeField]
		private GameObject[] cheats;

		private bool toggleState;
	}
}
