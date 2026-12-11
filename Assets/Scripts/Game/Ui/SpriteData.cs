using UnityEngine;

namespace RiseAndSwine.Ui
{
	public class SpriteData
	{
		// Serialized defaults for a sprite's bitmap size and subdivision count.
		private const int DefaultWidth = 16;
		private const int DefaultHeight = 16;
		private const int DefaultSubdivisions = 16;

		public SpriteData(string id, string name, string materialId, Material material, int selectionX, int selectionY, int selectionWidth, int selectionHeight, int pivotX, int pivotY, int UVx, int UVy, int width, int height, int subdivisions, int opaqueBorderPixels, string atlasMaterialPath, Rect uv)
		{
			Id = id;
			Name = name;
			this.MaterialId = materialId;
			Material = material;
			this.SelectionX = selectionX;
			this.SelectionY = selectionY;
			this.SelectionWidth = selectionWidth;
			this.SelectionHeight = selectionHeight;
			this.PivotX = pivotX;
			this.PivotY = pivotY;
			this.UVx = UVx;
			this.UVy = UVy;
			Width = width;
			Height = height;
			this.Subdivisions = subdivisions;
			this.OpaqueBorderPixels = opaqueBorderPixels;
			this.AtlasMaterialPath = atlasMaterialPath;
			this.UV = uv;
		}

		public string Id;

		public string Name;

		public string MaterialId;

		public Material Material;

		public int SelectionX;

		public int SelectionY;

		public int SelectionWidth;

		public int SelectionHeight;

		public int PivotX;

		public int PivotY;

		public int UVx;

		public int UVy;

		public int Width = DefaultWidth;

		public int Height = DefaultHeight;

		public int Subdivisions = DefaultSubdivisions;

		public int OpaqueBorderPixels;

		public string AtlasMaterialPath;

		public Rect UV;
	}
}
