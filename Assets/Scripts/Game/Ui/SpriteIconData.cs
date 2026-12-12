using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Ui
{
	public class SpriteIconData : MonoBehaviour
	{
		public static SpriteIconData Instance
		{
			get
			{
				if (s_instance == null)
				{
					GameObject prefab = Resources.Load<GameObject>("Utility/SpriteIconData");
					if (prefab != null)
					{
						GameObject instanceObject = Instantiate<GameObject>(prefab);
						s_instance = instanceObject.GetComponent<SpriteIconData>();
					}
					else
					{
						Debug.LogError("SpriteIconData: no Utility/SpriteIconData prefab.");
					}
				}
				return s_instance;
			}
		}

		private void Awake()
		{
			s_instance = this;
		}

		public SpriteIcon GetSpriteIcon(string tag)
		{
			if (icons == null || string.IsNullOrEmpty(tag))
			{
				return null;
			}
			foreach (SpriteIcon spriteIcon in icons)
			{
				if (spriteIcon.Tag.Equals(tag))
				{
					return spriteIcon;
				}
			}
			return null;
		}

		public List<string> Tags
		{
			get
			{
				if (m_iconTags == null || m_iconTags.Count == 0)
				{
					m_iconTags = new List<string>();
					foreach (SpriteIcon spriteIcon in icons)
					{
						m_iconTags.Add(spriteIcon.Tag);
					}
				}
				return m_iconTags;
			}
		}

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			s_instance = null;
		}

		private static SpriteIconData s_instance;

		[SerializeField]
		private List<SpriteIcon> icons;

		private List<string> m_iconTags;

		[Serializable]
		public class SpriteIcon
		{
			public SpriteIcon()
			{
				Tag = string.Empty;
				SpriteId = string.Empty;
				IconScale = 1f;
				AtlasReference = null;
			}

			[FormerlySerializedAs("tag")]
			public string Tag;

			[FormerlySerializedAs("spriteId")]
			public string SpriteId;

			[FormerlySerializedAs("scale")]
			public float IconScale;

			[FormerlySerializedAs("atlasReference")]
			public Material AtlasReference;

			[FormerlySerializedAs("quad")]
			[HideInInspector]
			public string Quad;
		}
	}
}
