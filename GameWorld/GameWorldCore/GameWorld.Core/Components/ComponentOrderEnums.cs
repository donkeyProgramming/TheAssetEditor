namespace GameWorld.Core.Components
{
    public enum ComponentUpdateOrderEnum
    {
        RenderEngine,
        Input,
        ModelInteraction,
        Navigation,
        Camera,
        ViewportSelection,
     
        
        Animation,

        Gizmo,
        SelectionComponent,
        Default,
    }

    public enum ComponentDrawOrderEnum
    {
        Default,

        RenderEngine,
        Gizmo,
        SelectionComponent,
        ModelOverlay,
    }
}
