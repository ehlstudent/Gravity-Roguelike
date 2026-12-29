using GravityRoguelike.VFX;
using UnityEngine;

namespace GravityRoguelike.World
{
    // One reusable set of visuals for the currently visited room.
    internal sealed class RedCoinDisplay
    {
        internal const float Scale = .5f;
        private readonly Transform plate;
        private readonly Transform[] coins = new Transform[RedCoinChallenge.Count];
        private readonly Sprite coinSprite, plateSprite;

        public RedCoinDisplay(Transform parent)
        {
            coinSprite = PixelSprite(new[]
            {
                "...kkkkkk...", "..krrrrrrk..", ".krhhhhrrdk.", "krhwwrrrrrdk",
                "krhrrddhrrdk", "krhrrddhrrdk", "krrrrddhrrdk", "krrrrddhrrdk",
                "kdrrrrrrrrdk", ".kddrrrrddk.", "..kddddddk..", "...kkkkkk..."
            });
            plateSprite = PixelSprite(new[]
            {
                "..yyyyyyyyyyyy..", ".ywwwwwwwwwwwwy.", ".oooooooooooooo.",
                "kkkkkkkkkkkkkkkk", "kgyggggggggggygk", "kkkkkkkkkkkkkkkk"
            });
            plate = Make(parent, "Challenge pressure plate", plateSprite, Color.yellow);
            for (int i = 0; i < coins.Length; i++)
                coins[i] = Make(parent, $"Red coin {i + 1}", coinSprite, Color.red);
            Hide();
        }

        private static Sprite PixelSprite(string[] rows)
        {
            int width = rows[0].Length, height = rows.Length;
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                texture.SetPixel(x, height - 1 - y, rows[y][x] switch
                {
                    'k' => new Color32(45, 12, 47, 255), 'r' => new Color32(255, 40, 62, 255),
                    'd' => new Color32(161, 11, 57, 255), 'h' => new Color32(255, 145, 111, 255),
                    'w' => new Color32(255, 248, 198, 255), 'y' => new Color32(255, 219, 28, 255),
                    'o' => new Color32(241, 134, 15, 255), 'g' => new Color32(121, 92, 136, 255),
                    _ => new Color32(0, 0, 0, 0)
                });
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0, 0, width, height), Vector2.one * .5f, 10f, 0, SpriteMeshType.FullRect);
        }

        private static Transform Make(Transform parent, string name, Sprite sprite, Color tint)
        {
            var art = new GameObject(name).AddComponent<SpriteRenderer>();
            art.transform.SetParent(parent, false);
            art.transform.localScale = Vector3.one * Scale;
            art.sprite = sprite;
            art.sortingOrder = 18;
            var glow = new GameObject("Glow").AddComponent<SpriteRenderer>();
            glow.transform.SetParent(art.transform, false);
            glow.sprite = VfxAssets.SoftCircle;
            glow.sharedMaterial = VfxAssets.GlowMaterial;
            glow.color = tint * new Color(1, 1, 1, .65f);
            glow.sortingOrder = 17;
            glow.transform.localScale = Vector3.one * 3f;
            return art.transform;
        }

        public void ShowPlate(Vector2 position)
        {
            plate.position = position;
            plate.gameObject.SetActive(true);
        }

        public void ShowCoins(Vector2[] positions)
        {
            plate.gameObject.SetActive(false);
            for (int i = 0; i < coins.Length; i++)
            {
                coins[i].position = positions[i];
                coins[i].gameObject.SetActive(true);
            }
        }

        public void HideCoin(int index) => coins[index].gameObject.SetActive(false);

        public void Hide()
        {
            plate.gameObject.SetActive(false);
            foreach (var coin in coins) coin.gameObject.SetActive(false);
        }

        public void Dispose()
        {
            foreach (var sprite in new[] { coinSprite, plateSprite })
            {
                Object.Destroy(sprite.texture);
                Object.Destroy(sprite);
            }
        }
    }
}
