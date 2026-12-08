using UnityEngine;

namespace RiseAndSwine.Ui
{
	public class SpriteData
	{
		public SpriteData(string id, string name, string materialId, Material material, int selectionX, int selectionY, int selectionWidth, int selectionHeight, int pivotX, int pivotY, int UVx, int UVy, int width, int height, int subdivisions, int opaqueBorderPixels, string atlasMaterialPath, Rect uv)
		{
			this.id = id;
			this.name = name;
			this.MaterialId = materialId;
			this.material = material;
			this.SelectionX = selectionX;
			this.SelectionY = selectionY;
			this.SelectionWidth = selectionWidth;
			this.SelectionHeight = selectionHeight;
			this.PivotX = pivotX;
			this.PivotY = pivotY;
			this.UVx = UVx;
			this.UVy = UVy;
			this.width = width;
			this.height = height;
			this.Subdivisions = subdivisions;
			this.OpaqueBorderPixels = opaqueBorderPixels;
			this.AtlasMaterialPath = atlasMaterialPath;
			this.uv = uv;
		}

		public string id;

		public string name;

		public string MaterialId;

		public Material material;

		public int SelectionX;

		public int SelectionY;

		public int SelectionWidth;

		public int SelectionHeight;

		public int PivotX;

		public int PivotY;

		public int UVx;

		public int UVy;

		public int width = 16;

		public int height = 16;

		public int Subdivisions = 16;

		public int OpaqueBorderPixels;

		public string AtlasMaterialPath;

		public Rect uv;
	}
}
