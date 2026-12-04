namespace FLOMASTER.Models
{
    /// <summary>Состояние лаунчера для статус-бара: Ready — зелёная точка, остальные — оранжевая.</summary>
    public enum LauncherState
    {
        Ready,
        Launching,
        Scanning
    }
}
