using System;
using PMR_Command;

namespace PMR
{
    internal static class CliCommandUndo
    {
        internal static CliUndoAction TakeUndo(CliCommandInfo info)
        {
            // Receipt providers own their reversal policy, including returning no receipt.
            if (info.Command is ICliUndoSource source)
                return source.TakeUndo();

            if (!(info.Command is BaseCommand command) ||
                !info.CommandType.IsDefined(typeof(RegisterCommandUndoAttribute), true))
                return null;

            PMR_BaseSystem host = command.Owner;
            int version = command.RegistrationVersion;
            BaseCommand snapshot = command.CaptureUndoState();
            return new CliUndoAction(() =>
            {
                if (host == null || !host.IsInitialized ||
                    command.RegistrationVersion != version ||
                    !ReferenceEquals(command.Owner, host) || !host.HasCommand(command))
                    return false;

                snapshot.Undo();
                return !(snapshot is ICliCommandStatus status) || status.LastSucceeded;
            });
        }
    }
}
