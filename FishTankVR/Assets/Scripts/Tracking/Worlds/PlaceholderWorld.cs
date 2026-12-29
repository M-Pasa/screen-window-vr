using UnityEngine;

namespace FishTank
{
    internal sealed class PlaceholderWorld : IVirtualWorld
    {
        private readonly Transform spinner;
        private readonly Material material;

        public string Id { get; }
        public string DisplayName { get; }
        public Color BackgroundColor { get; }
        public Color AmbientColor => new Color(0.25f, 0.25f, 0.30f);
        public float MaxDepthMm { get; }
        public bool IsAnimated => true;
        public GameObject Root { get; }

        public PlaceholderWorld(string id, string displayName, float maxDepthMm, Color color,
            Color backgroundColor, int layer, Shader shader)
        {
            Id = id;
            DisplayName = displayName;
            MaxDepthMm = maxDepthMm;
            BackgroundColor = backgroundColor;
            Root = new GameObject($"World · {displayName}") { layer = layer };
            material = new Material(shader);
            material.SetColor("_BaseColor", color);

            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.layer = layer;
            cube.transform.SetParent(Root.transform, false);
            cube.transform.position = OffAxisProjection.ToUnity(new Vector3(0, 0, -600));
            cube.transform.localScale = new Vector3(120, 120, 120);
            cube.GetComponent<MeshRenderer>().sharedMaterial = material;
            Object.Destroy(cube.GetComponent<Collider>());
            spinner = cube.transform;
        }

        public void SetActive(bool active) => Root.SetActive(active);

        public void UpdateWorld(double worldTimeSeconds)
        {
            if (spinner != null)
                spinner.localRotation = Quaternion.Euler(20f, (float)(worldTimeSeconds * 35.0), 0f);
        }

        public void Dispose()
        {
            if (Root != null)
                Object.Destroy(Root);
            if (material != null)
                Object.Destroy(material);
        }
    }
}
