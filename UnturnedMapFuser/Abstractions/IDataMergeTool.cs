using UnturnedMapFuser.Services;

namespace UnturnedMapFuser.Abstractions
{
    public interface IDataMergeTool
    {
        void ReadData(CopyMap copyMap);
        void CombineAndSaveData(OutputMap outputMap);
    }
}
