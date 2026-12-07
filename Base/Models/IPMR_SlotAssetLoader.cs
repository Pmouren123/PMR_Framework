using System;
using System.Threading;
using System.Threading.Tasks;

namespace PMR_Model
{
    /// <summary>One acquired resource reference. Its Slot owns disposal after a successful transfer.</summary>
    public interface IPMR_SlotAssetLease<out T> : IDisposable where T : UnityEngine.Object
    {
        T Asset { get; }
    }

    /// <summary>On failure/cancellation, implementations must release acquisitions before throwing.</summary>
    public interface IPMR_SlotAssetLoader
    {
        Task<IPMR_SlotAssetLease<T>> LoadAsync<T>(object key, CancellationToken cancellationToken)
            where T : UnityEngine.Object;
    }
}
