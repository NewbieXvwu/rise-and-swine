using System;
using System.Collections.Generic;
using UnityEngine;

namespace RiseAndSwine.Ui
{
	public class SpriteIconData : MonoBehaviour
	{
		public static SpriteIconData Instance
		{
			get
			{
				if (SpriteIconData.s_instance == null)
				{
					GameObject gameObject = Resources.Load<GameObject>("Utility/SpriteIconData");
					if (gameObject != null)
					{
						GameObject gameObject2 = Instantiate<GameObject>(gameObject);
						SpriteIconData.s_instance = gameObject2.GetComponent<SpriteIconData>();
					}
				}
				return SpriteIconData.s_instance;
			}
		}

		private void Awake()
		{
			SpriteIconData.s_instance = this;
		}

		public SpriteIcon GetSpriteIcon(string tag)
		{
			if (icons == null || string.IsNullOrEmpty(tag))
			{
				return null;
			}
			foreach (SpriteIcon spriteIcon in icons)
			{
				if (spriteIcon.tag.Equals(tag))
				{
					return spriteIcon;
				}
			}
			return null;
		}

		public List<string> GetTags()
		{
			if (iconTags == null || iconTags.Count == 0)
			{
				iconTags = new List<string>();
				foreach (SpriteIcon spriteIcon in icons)
				{
					iconTags.Add(spriteIcon.tag);
				}
			}
			return iconTags;
		}

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			SpriteIconData.s_instance = null;
		}

		private static SpriteIconData s_instance;

		[SerializeField]
		private List<SpriteIcon> icons;

		private List<string> iconTags;

		[Serializable]
		public class SpriteIcon
		{
			public SpriteIcon()
			{
				tag = string.Empty;
				spriteId = string.Empty;
				scale = 1f;
				atlasReference = null;
			}

			public string tag;

			public string spriteId;

			public float scale;

			public Material atlasReference;

			[HideInInspector]
			public string quad;
		}
	}
}
