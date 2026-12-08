using System;
using RiseAndSwine.Core;
using RiseAndSwine.Modding;
using RiseAndSwine.Parts;
using RiseAndSwine.Presentation;
using RiseAndSwine.Ui;
using TMPro;
using UnityEngine;

namespace RiseAndSwine.Construction
{
	public class PartCounter : MonoBehaviour
	{
		private void Awake()
		{
			m_text = GetComponent<TextMeshPro>();
			EventManager.Connect<PartCountChanged>(new EventManager.OnEvent<PartCountChanged>(ReceivePartCountChangedEvent));
		}

		private void OnDestroy()
		{
			EventManager.Disconnect<PartCountChanged>(new EventManager.OnEvent<PartCountChanged>(ReceivePartCountChangedEvent));
		}

		private void ReceivePartCountChangedEvent(PartCountChanged data)
		{
			if (data.partId == Id)
			{
				m_text.text = data.count.ToString();
				GameObject icon = transform.parent.GetComponent<DraggableButton>().Icon;
				if (icon)
				{
					Renderer[] componentsInChildren = icon.GetComponentsInChildren<Renderer>();
					if (componentsInChildren != null)
					{
						for (int i = 0; i < componentsInChildren.Length; i++)
						{
							componentsInChildren[i].sharedMaterial = GetAtlasMaterial(componentsInChildren[i].sharedMaterial, data.count);
						}
					}
				}
			}
		}

		private Material GetAtlasMaterial(Material currentAtlasMaterial, int index)
		{
			int num = 0;
			if (currentAtlasMaterial != null)
			{
				if (currentAtlasMaterial.name.StartsWith("IngameAtlas2"))
				{
					num = 1;
				}
				else if (currentAtlasMaterial.name.StartsWith("IngameAtlas3"))
				{
					num = 2;
				}
			}
			Material result;
			if (index == 0)
			{
				if (num == 0)
				{
					result = transform.parent.GetComponent<Renderer>().sharedMaterials[1];
				}
				else
				{
					result = AtlasMaterials.Instance.GrayMaterials[num];
				}
			}
			else if (num == 0)
			{
				result = transform.parent.GetComponent<Renderer>().sharedMaterials[0];
			}
			else
			{
				result = AtlasMaterials.Instance.RenderQueueMaterials[num];
			}
			return result;
		}

		/// <summary>
		/// The part whose count the counter shows. PartSelector sets it as the
		/// part's old integer (<see cref="m_partType" />) until I2-7 of the
		/// resource IDs note.
		/// </summary>
		public ResourceId Id => LegacyPartIds.ToId(m_partType);

		public BasePart.PartType m_partType;

		private TextMeshPro m_text;
	}
}
