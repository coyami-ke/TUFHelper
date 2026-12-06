using UnityEngine;

namespace TUFHelper.Multiplayer
{
    // Skull texture and cutouts ported from tufplay-multiplayer/Overlay/LeaderboardRowView.cs.
    internal static class MultiplayerGameplaySprites
    {
        private static Sprite _deathIconSprite, circle;
        public static Sprite Skull => GetDeathIconSprite();
        public static Sprite Circle
        {
            get
            {
                if (circle != null) return circle;
                const int size = 64;
                var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
                for (var y = 0; y < size; y++) for (var x = 0; x < size; x++)
                {
                    var distance = Vector2.Distance(new Vector2(x + .5f, y + .5f), new Vector2(32, 32));
                    texture.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(32 - distance)));
                }
                texture.Apply(false, true);
                circle = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(.5f, .5f)); return circle;
            }
        }
    private static Sprite GetDeathIconSprite()
    {
        if (_deathIconSprite != null)
        {
            return _deathIconSprite;
        }

        const int size = 48;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };

        var clear = new Color(1f, 1f, 1f, 0f);
        var white = Color.white;
        var center = new Vector2(24f, 20f);

        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                texture.SetPixel(x, y, clear);
            }
        }

        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var point = new Vector2(x + 0.5f, y + 0.5f);
                var head = Vector2.Distance(point, center) <= 15.5f;
                var jaw = x >= 14 && x <= 34 && y >= 6 && y <= 18;
                var chin = x >= 17 && x <= 31 && y >= 2 && y <= 9;
                if (head || jaw || chin)
                {
                    texture.SetPixel(x, y, white);
                }
            }
        }

        CutCircle(texture, 18f, 23f, 4.1f);
        CutCircle(texture, 30f, 23f, 4.1f);
        CutTriangle(texture, new Vector2(24f, 17f), 4.8f, 6.2f);

        for (var x = 18; x <= 30; x += 4)
        {
            for (var y = 3; y <= 10; y++)
            {
                texture.SetPixel(x, y, clear);
            }
        }

        texture.Apply(false, true);
        _deathIconSprite = Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
        return _deathIconSprite;
    }
    private static void CutCircle(Texture2D texture, float centerX, float centerY, float radius)
    {
        var clear = new Color(1f, 1f, 1f, 0f);
        var radiusSquared = radius * radius;
        for (var y = 0; y < texture.height; y++)
        {
            for (var x = 0; x < texture.width; x++)
            {
                var dx = x + 0.5f - centerX;
                var dy = y + 0.5f - centerY;
                if ((dx * dx) + (dy * dy) <= radiusSquared)
                {
                    texture.SetPixel(x, y, clear);
                }
            }
        }
    }
    private static void CutTriangle(Texture2D texture, Vector2 center, float width, float height)
    {
        var clear = new Color(1f, 1f, 1f, 0f);
        for (var y = 0; y < texture.height; y++)
        {
            for (var x = 0; x < texture.width; x++)
            {
                var localY = y + 0.5f - center.y;
                if (localY < 0f || localY > height)
                {
                    continue;
                }

                var halfWidth = Mathf.Lerp(width * 0.5f, 0f, localY / height);
                if (Mathf.Abs(x + 0.5f - center.x) <= halfWidth)
                {
                    texture.SetPixel(x, y, clear);
                }
            }
        }
    }
    }
}
