namespace LuaActions {
    // Shared view DTO used by the integrated gameplay helpers, without a companion application dependency.
    public sealed class CompanionView {
        public int cx,cy,step,width,height,mapX,mapY,mapWidth,mapHeight;
        public string Lua(){return "{cx="+cx+",cy="+cy+",step="+step+",width="+width+",height="+height+"}";}
    }
}
