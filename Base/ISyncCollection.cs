namespace PMR
{
    /// <summary>可同步集合接口, SyncVar 脏检测时通过此接口序列化内容而非引用</summary>
    public interface ISyncCollection
    {
        bool IsDirty { get; }
        void ClearDirty();
        void Serialize(PMR_BinaryWriter writer);
        void Deserialize(PMR_BinaryReader reader);
    }
}
