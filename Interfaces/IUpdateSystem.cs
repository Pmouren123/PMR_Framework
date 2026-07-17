namespace PMR
{
    public interface IUpdateSystem
    {
        void OnSystemUpdate();
    }

    public interface ILateUpdateSystem
    {
        void OnSystemLateUpdate();
    }

    public interface IFixedUpdateSystem
    {
        void OnSystemFixedUpdate();
    }
}
