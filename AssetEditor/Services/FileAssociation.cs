namespace AssetEditor.Services
{
    /// <summary>A kind of file that Windows opens in AssetEditor.</summary>
    public class FileAssociation(string extension, string fileType, string name)
    {
        public string Extension { get; } = extension;
        /// <summary>The name of the file type AssetEditor registers with Windows for it.</summary>
        public string FileType { get; } = fileType;
        /// <summary>What Windows calls files of this type.</summary>
        public string Name { get; } = name;
    }
}
