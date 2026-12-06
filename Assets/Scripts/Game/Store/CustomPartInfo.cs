using System;
using System.Collections.Generic;
using RiseAndSwine.Parts;
using UnityEngine;

namespace RiseAndSwine.Store
{
	[Serializable]
	public class CustomPartInfo
	{
		public BasePart.PartType PartType
		{
			get
			{
				return partType;
			}
		}

		public List<BasePart> PartList
		{
			get
			{
				return customParts;
			}
		}

		[SerializeField]
		private BasePart.PartType partType;

		[SerializeField]
		private List<BasePart> customParts;
	}
}
