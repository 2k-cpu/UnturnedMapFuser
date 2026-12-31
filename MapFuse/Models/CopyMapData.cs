using MapFuse.Services;

namespace MapFuse.Models
{
    public class CopyMapData<T> where T : class
    {
        public CopyMap CopyMap { get; set; }
        public T Content { get; set; }
    }
}
