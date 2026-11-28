using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;

namespace PMR
{
    // Lifecycle boundaries finish cleanup before reporting failures. Never use this for business dispatch.
    internal sealed class PMR_LifecycleErrors
    {
        private List<Exception> errors;

        internal void Capture(Action cleanup, string operation)
        {
            try { cleanup(); }
            catch (Exception error)
            {
                if (errors == null) errors = new List<Exception>();
                errors.Add(new InvalidOperationException("[PMR] " + operation, error));
            }
        }

        internal void ThrowIfAny(string message)
        {
            if (errors != null) throw new AggregateException("[PMR] " + message, errors);
        }

        internal void Rethrow(Exception original, string message)
        {
            if (errors == null) ExceptionDispatchInfo.Capture(original).Throw();
            errors.Insert(0, original);
            throw new AggregateException("[PMR] " + message, errors);
        }
    }
}
