namespace PMR_Model
{
    public interface IModel
    {
    }

    internal interface IPMR_ModelLifecycle
    {
        void InitModel();
        void DisposeModel();
    }
}
