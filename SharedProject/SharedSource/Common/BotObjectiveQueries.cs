using System;
using Barotrauma;
using Barotrauma.Items.Components;

namespace ImprovedBots.Common;

/// <summary>
/// Shared allocation-free <see cref="AIObjectiveManager"/> and <see cref="AIObjectiveOperateItem"/>
/// inspection helpers used across features.
/// </summary>
public static class BotObjectiveQueries
{
    public static bool IsItemActivelyOperatedOrSelected(Item? targetItem)
    {
        if (targetItem == null || targetItem.Removed) { return false; }

        var characters = Character.CharacterList;
        for (int i = 0; i < characters.Count; i++)
        {
            var c = characters[i];
            if (c == null || c.Removed || c.IsDead) { continue; }

            if (!c.IsBot && c.SelectedItem == targetItem)
            {
                return true;
            }

            if (c.IsBot && c.AIController is HumanAIController hai &&
                hai.ObjectiveManager.CurrentObjective is AIObjectiveOperateItem operate &&
                operate.GetTarget()?.Item == targetItem)
            {
                return true;
            }
        }

        return false;
    }

    public static AIObjectiveOperateItem? FindOperateOrder<TComponent>(
        AIObjectiveManager? manager,
        Func<AIObjectiveOperateItem, TComponent, bool>? predicate = null)
        where TComponent : ItemComponent
    {
        if (manager == null) { return null; }

        if (manager.CurrentOrder is AIObjectiveOperateItem orderOp &&
            orderOp.Component is TComponent orderComp &&
            (predicate == null || predicate(orderOp, orderComp)))
        {
            return orderOp;
        }

        var orders = manager.CurrentOrders;
        for (int i = 0; i < orders.Count; i++)
        {
            if (orders[i].Objective is AIObjectiveOperateItem slotOp &&
                slotOp.Component is TComponent slotComp &&
                (predicate == null || predicate(slotOp, slotComp)))
            {
                return slotOp;
            }
        }

        return null;
    }

    public static bool IsCurrentOrderOperating(
        Character? bot,
        ItemComponent? component,
        Func<AIObjectiveOperateItem, bool>? predicate = null)
    {
        if (bot?.AIController is not HumanAIController hai || component == null) { return false; }

        return hai.ObjectiveManager.CurrentOrder is AIObjectiveOperateItem op &&
               op.Component == component &&
               (predicate == null || predicate(op));
    }
}
