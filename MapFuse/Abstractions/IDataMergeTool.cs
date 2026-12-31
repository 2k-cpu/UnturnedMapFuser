using MapFuse.Services;

namespace MapFuse.Abstractions
{
    public interface IDataMergeTool
    {
        void ReadData(CopyMap copyMap);
        void CombineAndSaveData(OutputMap outputMap);
    }
}
