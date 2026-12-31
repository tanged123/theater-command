using UnityEngine;
using UnityEngine.EventSystems;

namespace GroundControlRts;

/// <summary>
/// Makes the whole row of a group on the game's map answer to the mouse as the mark behind it does. A click picks the one
/// unit whose mark it is. It then stands by itself as a target, and the next click picks another unit of the group.
/// </summary>
internal sealed class CommanderBlockClick : MonoBehaviour, IPointerClickHandler, IPointerEnterHandler, IPointerExitHandler
{
    private UnitMapIcon? icon;
    private bool hovered;

    /// <summary>Picks the unit.</summary>
    /// <param name="eventData">The click.</param>
    public void OnPointerClick(PointerEventData eventData)
    {
        if (icon != null && eventData.button == PointerEventData.InputButton.Left)
        {
            icon.ClickIcon(MapIcon.ClickSource.Mouse);
        }
    }

    /// <summary>Names the unit that a click would pick.</summary>
    /// <param name="eventData">Where the pointer is.</param>
    public void OnPointerEnter(PointerEventData eventData)
    {
        hovered = true;
        ShowName();
    }

    /// <summary>Takes the name away.</summary>
    /// <param name="eventData">Where the pointer is.</param>
    public void OnPointerExit(PointerEventData eventData)
    {
        HideName();
    }

    /// <summary>Changes the mark that stands for the group, or takes null when the row no longer answers.</summary>
    internal void Answer(UnitMapIcon? wanted)
    {
        if (ReferenceEquals(icon, wanted))
        {
            return;
        }

        icon = wanted;
        if (icon == null)
        {
            HideName();
        }
        else if (hovered)
        {
            ShowName();
        }
    }

    private void ShowName()
    {
        DynamicMap? map = SceneSingleton<DynamicMap>.i;
        if (icon != null && map != null)
        {
            map.DisplayTooltip(icon);
        }
    }

    /// <summary>Only when the pointer was here, because another mark's name may be on show.</summary>
    private void HideName()
    {
        DynamicMap? map = SceneSingleton<DynamicMap>.i;
        if (hovered && map != null)
        {
            map.HideTooltip();
        }

        hovered = false;
    }
}
