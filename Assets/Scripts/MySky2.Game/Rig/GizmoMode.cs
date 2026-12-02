namespace MySky2.Game.Rig
{
    /// <summary>
    /// Which optional debug gizmo layers are drawn. Cycled with G (§11.2):
    /// off -> cell grid -> view sphere -> both.
    /// </summary>
    public enum GizmoMode
    {
        Off = 0,
        CellGrid = 1,
        ViewSphere = 2,
        CellGridAndViewSphere = 3
    }
}
