using System;
using System.Collections;
using UnityEngine;

namespace RiseAndSwine.Core
{
	/// <summary>Its Awake is empty in this fork; the component stays because GameBuildCustomization.prefab carries it.</summary>
	public class GameBuildCustomization : MonoBehaviour
	{
		private void Awake()
		{
		}

		[SerializeField]
		private GameObject m_PromoPopupPrefab;
	}
}
