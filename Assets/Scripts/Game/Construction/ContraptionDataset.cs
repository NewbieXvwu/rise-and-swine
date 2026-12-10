using System.Collections.Generic;
using System.Xml.Serialization;
using RiseAndSwine.Parts;

namespace RiseAndSwine.Construction
{
	/// <summary>A contraption as it is saved: one entry per part with its grid cell, type, skin and rotation.</summary>
	[XmlRoot("ContraptionDataset")]
	public class ContraptionDataset
	{
		// Every XML name is given explicitly: the names are the save format, and a
		// name XmlSerializer took from a C# member or class would change with it.
		[XmlArray("ContraptionDatasetList")]
		[XmlArrayItem("ContraptionDatasetUnit")]
		public List<ContraptionDatasetUnit> ContraptionDatasetList
		{
			get
			{
				return m_contraptionDataSet;
			}
		}

		public void AddPart(int x, int y, int partType, int customPartIndex, BasePart.GridRotation rotation, bool flipped)
		{
			ContraptionDatasetUnit contraptionDatasetUnit = new ContraptionDatasetUnit();
			contraptionDatasetUnit.x = x;
			contraptionDatasetUnit.y = y;
			contraptionDatasetUnit.partType = partType;
			contraptionDatasetUnit.customPartIndex = customPartIndex;
			contraptionDatasetUnit.rot = (int)rotation;
			contraptionDatasetUnit.flipped = flipped;
			m_contraptionDataSet.Add(contraptionDatasetUnit);
		}

		protected List<ContraptionDatasetUnit> m_contraptionDataSet = new List<ContraptionDatasetUnit>();

		/// <summary>One saved part. The XML names are the save format.</summary>
		public class ContraptionDatasetUnit
		{
			[XmlAttribute("x")]
			public int x;

			[XmlAttribute("y")]
			public int y;

			[XmlAttribute("partType")]
			public int partType;

			[XmlAttribute("customPartIndex")]
			public int customPartIndex;

			[XmlAttribute("rot")]
			public int rot;

			[XmlAttribute("flipped")]
			public bool flipped;
		}
	}
}
