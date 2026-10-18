namespace PMR
{
    /// <summary>
    /// 单槽信箱。只放一件。Post 覆盖已有内容，TryPost 在槽已占用时失败。
    /// </summary>
    public class PMR_SingleSlotMailbox<T> : IMailbox<T>
    {
        private T item;
        private bool occupied;

        public int Count => occupied ? 1 : 0;
        public bool IsEmpty => !occupied;
        public bool HasItem => occupied;

        public void Post(T item)
        {
            this.item = item;
            occupied = true;
        }

        public bool TryPost(T item)
        {
            if (occupied)
                return false;

            this.item = item;
            occupied = true;
            return true;
        }

        public bool TryReceive(out T item)
        {
            if (!occupied)
            {
                item = default;
                return false;
            }

            item = this.item;
            this.item = default;
            occupied = false;
            return true;
        }

        public bool TryPeek(out T item)
        {
            if (!occupied)
            {
                item = default;
                return false;
            }

            item = this.item;
            return true;
        }

        public void Clear()
        {
            item = default;
            occupied = false;
        }
    }
}
