using GravityRoguelike.World;
using UnityEngine;

namespace GravityRoguelike.Economy
{
    internal static class MerchantRoomTemplate
    {
        // Keep the generator's assigned footprint and grid transform. Only the shop interior uses this template.
        public static RectInt Bounds(RoomData room)
        {
            int width = Mathf.Min(12, room.Width), height = Mathf.Min(7, room.Height);
            return new RectInt((room.Width-width)/2,(room.Height-height)/2,width,height);
        }
        public static void Build(RoomData room)
        {
            var bounds=Bounds(room);
            for (int y=0;y<room.Height;y++)
                for (int x=0;x<room.Width;x++)
                {
                    var p=new Vector2Int(x,y);
                    bool wall=bounds.Contains(p) && (x==bounds.xMin || x==bounds.xMax-1 || y==bounds.yMin || y==bounds.yMax-1);
                    room.SetCell(p,wall ? CellType.Solid : CellType.Empty);
                }
        }
    }
}
