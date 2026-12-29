using UnityEngine;

namespace GroundControlRts;

/// <summary>YOURS, the launch site: the rocket on its way and the two satellites that can be bought.</summary>
internal sealed partial class CommanderEconomyUi
{
    /// <summary>Where the side's rocket is, or when the next one can go.</summary>
    private static string DescribeLaunch(in CommanderLaunchService.Status status)
    {
        string load = CommanderLaunchService.NameOf(status.Load);
        string clock = CommanderLaunchService.Clock(status.StageLeft);
        return status.Stage switch
        {
            CommanderStarFront.Stage.OnPad => $"{load} on the pad, liftoff in {clock}",
            CommanderStarFront.Stage.Climbing => $"{load} climbing, in orbit in {clock}",
            CommanderStarFront.Stage.Deploying => $"{load} hits {status.Target} in {clock}",
            CommanderStarFront.Stage.Falling => $"Strike falling on {status.Target}",
            _ => status.ReadyIn > 0f ? $"next rocket in {CommanderLaunchService.Clock(status.ReadyIn)}" : "ready to launch",
        };
    }

    private static string DescribeLoad(in CommanderLaunchService.Status status, CommanderStarFront.Load load)
    {
        if (load == CommanderStarFront.Load.Strike)
        {
            return CommanderEconomyService.IsProgrammeLocked(CommanderGameAccess.GetLocalHq(), CommanderProgramme.StrikeSatellites) ? "needs research"
                : status.Target.Length > 0 ? $"hits {status.Target}" : "no enemy base to hit";
        }

        return status.RadarLeft > 0f
            ? $"in orbit for {CommanderLaunchService.Clock(status.RadarLeft)}"
            : $"shows the enemy, {CommanderLaunchService.RadarSeconds / 60f:0} min";
    }

    private float DrawLaunches(Rect view, float y, float funds)
    {
        CommanderLaunchService.Status status = CommanderLaunchService.Instance?.GetStatus() ?? default;
        bool busy = status.Stage != CommanderStarFront.Stage.Waiting;

        // A rocket flies on, and a radar works on, after its site was lost.
        if (status.Building == null && !busy && status.RadarLeft <= 0f)
        {
            return y;
        }

        y = DrawSection(view, y, "Launch site", 1, string.Empty);
        DrawRow(new Rect(0f, y, view.width, RowHeight), status.Building, status.Building != null ? "Launch Site" : "Launch Site lost", DescribeLaunch(status), null, enabled: false, CommanderUiTheme.Button);
        y += RowHeight;
        foreach (CommanderStarFront.Load load in new[] { CommanderStarFront.Load.Radar, CommanderStarFront.Load.Strike })
        {
            bool open = CommanderLaunchService.GetBlock(CommanderGameAccess.GetLocalHq(), status, load).Length == 0;
            if (DrawRow(
                new Rect(0f, y, view.width, RowHeight),
                null,
                CommanderLaunchService.NameOf(load),
                DescribeLoad(status, load),
                $"Launch {CommanderEconomyService.FundsLabel(CommanderLaunchService.PriceOf(load))}",
                open,
                CommanderUiTheme.Button))
            {
                CommanderLaunchService.Instance?.Launch(load);
            }

            y += RowHeight;
        }

        return y + 8f;
    }
}
