using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using ILRepacking;
using Microsoft.Build.Framework;

namespace ILRepack.Lib.MSBuild.Task
{
    public class ILRepack : Microsoft.Build.Utilities.Task, IDisposable
    {
        #region Variables

        private string _attributeFile;
        private string _logFile;
        private string _outputFile;
        private string _keyFile;
        private string _keyContainer;
        private ILRepacking.ILRepack.Kind _targetKind;
        private string _excludeFileTmpPath;

        #endregion

        #region Fields

        /// <summary>
        ///     Specifies a key file to sign the output assembly.
        /// </summary>
        public virtual string KeyFile
        {
            get => _keyFile;
            set => _keyFile = BuildPath(ConvertEmptyToNull(value));
        }

        /// <summary>
        ///     Specifies a key container to use.
        /// </summary>
        public virtual string KeyContainer
        {
            get => _keyContainer;
            set => _keyContainer = value;
        }

        /// <summary>
        ///     Specifies a log file to output log information.
        /// </summary>
        public virtual string LogFile
        {
            get => _logFile;
            set => _logFile = BuildPath(ConvertEmptyToNull(value));
        }

        /// <summary>
        ///     Merges types with identical names into one.
        /// </summary>
        public virtual bool Union { get; set; }

        /// <summary>
        ///     Enable/disable symbol file generation.
        /// </summary>
        public virtual bool DebugInfo { get; set; }

        /// <summary>
        ///     Take assembly attributes from the given assembly file.
        ///     Can't be used together with CopyAttributes; setting both makes the merge fail.
        /// </summary>
        public virtual string AttributeFile
        {
            get => _attributeFile;
            set => _attributeFile = BuildPath(ConvertEmptyToNull(value));
        }

        /// <summary>
        ///     Copy assembly attributes (by default, only the primary assembly attributes are copied).
        /// </summary>
        public virtual bool CopyAttributes { get; set; }

        /// <summary>
        ///     Stores file:line debug information as type/method attributes (requires PDB).
        /// </summary>
        public virtual bool LineIndexation { get; set; }

        /// <summary>
        ///     Allows multiple attributes (if type allows).
        ///     Only works when CopyAttributes is true; otherwise, the merge fails.
        /// </summary>
        public virtual bool AllowMultiple { get; set; }

        /// <summary>
        ///     Target assembly kind (Exe|Dll|WinExe|SameAsPrimaryAssembly).
        /// </summary>
        public virtual string TargetKind
        {
            get => _targetKind.ToString();
            set
            {
                if (Enum.IsDefined(typeof(ILRepacking.ILRepack.Kind), value))
                {
                    _targetKind = (ILRepacking.ILRepack.Kind)Enum.Parse(typeof(ILRepacking.ILRepack.Kind), value);
                }
                else
                {
                    Log.LogWarning("TargetKind should be [Exe|Dll|" +
                                   "WinExe|SameAsPrimaryAssembly]; " +
                                   "set to SameAsPrimaryAssembly");
                    _targetKind = ILRepacking.ILRepack.Kind.SameAsPrimaryAssembly;
                }
            }
        }

        /// <summary>
        ///     Target platform (v2 and v4 supported).
        /// </summary>
        public virtual string TargetPlatformVersion { get; set; }

        /// <summary>
        ///     Path of the directory where the target platform is located.
        /// </summary>
        public virtual string TargetPlatformDirectory { get; set; }

        /// <summary>
        ///     Merge assembly XML documentation.
        /// </summary>
        public bool XmlDocumentation { get; set; }

        /// <summary>
        ///     List of paths to use as "include directories" when attempting to merge assemblies.
        /// </summary>
        public virtual ITaskItem[] LibraryPath { get; set; } = Array.Empty<ITaskItem>();

        /// <summary>
        ///     Makes all types internal, except those in the first input assembly and the types its public API uses.
        /// </summary>
        public virtual bool Internalize { get; set; }

        /// <summary>
        ///     Rename all internalized types (to be used when Internalize is enabled).
        /// </summary>
        public virtual bool RenameInternalized { get; set; }

        /// <summary>
        ///     Do not internalize types marked as Serializable.
        /// </summary>
        public virtual bool ExcludeInternalizeSerializable { get; set; }

        /// <summary>
        ///     Assembly names, or regular expressions that match full type names, to keep from being internalized.
        ///     Ignored if Internalize is false.
        /// </summary>
        public virtual ITaskItem[] InternalizeExclude { get; set; }

        /// <summary>
        ///     List of specific assemblies to internalize.
        /// </summary>
        public virtual ITaskItem[] InternalizeAssembly { get; set; }

        /// <summary>
        ///     Output name for the merged assembly.
        /// </summary>
        [Required]
        public virtual string OutputFile
        {
            get => _outputFile;
            set => _outputFile = ConvertEmptyToNull(value);
        }

        /// <summary>
        ///     List of assemblies that will be merged.
        /// </summary>
        [Required]
        public virtual ITaskItem[] InputAssemblies { get; set; } = Array.Empty<ITaskItem>();

        /// <summary>
        ///     Set the key file but don't sign the assembly.
        /// </summary>
        public virtual bool DelaySign { get; set; }

        /// <summary>
        ///     Allows duplicating resources in the output assembly (by default, they're ignored).
        /// </summary>
        public virtual bool AllowDuplicateResources { get; set; }

        /// <summary>
        ///     Namespaces whose types may exist in more than one input assembly, including sub-namespaces.
        ///     Separate them with commas, without spaces.
        /// </summary>
        public virtual string AllowedDuplicateNamespaces { get; set; }

        /// <summary>
        ///     Allows assemblies with Zero PeKind (but only IL will get merged).
        /// </summary>
        public virtual bool ZeroPeKind { get; set; }

        /// <summary>
        ///     Has no effect, because ILRepack does not use it.
        /// </summary>
        public virtual bool Parallel { get; set; } = true;

        /// <summary>
        ///     Has no effect in this task. Only ILRepack's command line tool pauses.
        /// </summary>
        public virtual bool PauseBeforeExit { get; set; }

        /// <summary>
        ///     Logs more details about the merge to the console, and to LogFile if set.
        ///     If MSBuild builds several projects at once, the console may show only part of it.
        /// </summary>
        public virtual bool Verbose { get; set; }

        /// <summary>
        ///     Does not add the embedded resource 'ILRepack.List' with all merged assembly names.
        /// </summary>
        public virtual bool NoRepackRes { get; set; }

        /// <summary>
        ///     Has no effect. List the input assemblies in an ItemGroup instead, where MSBuild resolves wildcards (e.g., `*.dll`).
        /// </summary>
        public virtual bool Wildcards { get; set; }

        /// <summary>
        ///     Attribute class names (e.g., `MyDropAttribute`), separated by semicolons without spaces.
        ///     Members marked with any of them are dropped during merging.
        /// </summary>
        public virtual string RepackDropAttribute { get; set; }

        /// <summary>
        ///     Merge IL Linker file XML resources from Microsoft assemblies (optional). Same-named XML resources ('ILLink.*.xml') will be combined during merging.
        /// </summary>
        public virtual bool MergeIlLinkerFiles { get; set; }

        #endregion

        #region Public methods

        /// <summary>
        ///     Executes ILRepack with specified options.
        /// </summary>
        /// <returns>Returns true if it's successful.</returns>
        public override bool Execute()
        {
            if (Repack())
            {
                return true;
            }

            // Release the assemblies a failed merge left open, so the next build can overwrite them.
            GC.Collect();
            GC.WaitForPendingFinalizers();
            return false;
        }

        #endregion

        #region Private methods

        /// <summary>
        ///     Merges the assemblies in its own method, so everything a failed merge used can be garbage collected.
        /// </summary>
        /// <returns>Returns true if it's successful.</returns>
        [MethodImpl(MethodImplOptions.NoInlining)]
        private bool Repack()
        {
            var repackOptions = new RepackOptions
            {
                KeyFile = _keyFile,
                KeyContainer = _keyContainer,
                LogFile = _logFile,
                LogVerbose = Verbose,
                NoRepackRes = NoRepackRes,
                UnionMerge = Union,
                DebugInfo = DebugInfo,
                CopyAttributes = CopyAttributes,
                AttributeFile = AttributeFile,
                AllowMultipleAssemblyLevelAttributes = AllowMultiple,
                TargetKind = _targetKind,
                TargetPlatformVersion = TargetPlatformVersion,
                TargetPlatformDirectory = TargetPlatformDirectory,
                XmlDocumentation = XmlDocumentation,
                Internalize = Internalize,
                RenameInternalized = RenameInternalized,
                ExcludeInternalizeSerializable = ExcludeInternalizeSerializable,
                DelaySign = DelaySign,
                AllowDuplicateResources = AllowDuplicateResources,
                AllowZeroPeKind = ZeroPeKind,
                Parallel = Parallel,
                PauseBeforeExit = PauseBeforeExit,
                OutputFile = _outputFile,
                AllowWildCards = Wildcards,
                RepackDropAttribute = RepackDropAttribute,
                MergeIlLinkerFiles = MergeIlLinkerFiles,
                LineIndexation = LineIndexation,
            };

            repackOptions.AllowedDuplicateNameSpaces.AddRange(
                ParseDuplicateNamespacesOption(AllowedDuplicateNamespaces));

            var logger = new Logger
            {
                ShouldLogVerbose = repackOptions.LogVerbose
            };

            try
            {
                // Attempt to create output directory if it does not exist.
                string outputPath = Path.GetDirectoryName(OutputFile);
                if (outputPath != null && !Directory.Exists(outputPath))
                {
                    try
                    {
                        Directory.CreateDirectory(outputPath);
                    }
                    catch (Exception ex)
                    {
                        Log.LogErrorFromException(ex);
                        return false;
                    }
                }

                // Assemblies to be merged.
                var assemblies = new string[InputAssemblies.Length];
                for (var i = 0; i < InputAssemblies.Length; i++)
                {
                    assemblies[i] = InputAssemblies[i].ItemSpec;
                    if (string.IsNullOrEmpty(assemblies[i]))
                    {
                        throw new Exception($"Invalid assembly path on item index {i}");
                    }

                    if (!File.Exists(assemblies[i]) && !File.Exists(BuildPath(assemblies[i])))
                    {
                        throw new Exception($"Unable to resolve assembly '{assemblies[i]}'");
                    }

                    Log.LogMessage(MessageImportance.High, "Added assembly '{0}'", assemblies[i]);
                }

                // Assembly names and type patterns that should not be internalized.
                if (InternalizeExclude != null)
                {
                    var internalizeExclude = new string[InternalizeExclude.Length];
                    if (Internalize)
                    {
                        for (var i = 0; i < InternalizeExclude.Length; i++)
                        {
                            internalizeExclude[i] = InternalizeExclude[i].ItemSpec;
                            if (string.IsNullOrEmpty(internalizeExclude[i]))
                            {
                                throw new Exception(
                                    $"Invalid internalize exclude pattern at item index {i}. Pattern cannot be blank.");
                            }

                            Log.LogMessage(MessageImportance.High,
                                "Excluding namespaces/types matching pattern '{0}' from being internalized",
                                internalizeExclude[i]);
                        }

                        // ILRepack reads these names and patterns from a file, so write them to a temporary one.
                        _excludeFileTmpPath = Path.GetTempFileName();
                        File.WriteAllLines(_excludeFileTmpPath, internalizeExclude);
                        repackOptions.ExcludeFile = _excludeFileTmpPath;
                    }
                }

                repackOptions.InputAssemblies = assemblies;

                if (InternalizeAssembly != null && InternalizeAssembly.Any())
                {
                    repackOptions.InternalizeAssemblies = InternalizeAssembly.Select(i => StripExtension(i.ItemSpec)).ToArray();
                }

                if (!string.IsNullOrWhiteSpace(repackOptions.RepackDropAttribute))
                {
                    repackOptions.RepackDropAttributes.UnionWith(RepackDropAttribute.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries));
                }

                // Folders ILRepack searches for the assemblies that the inputs reference.
                var searchPath = new List<string> { "." };
                searchPath.AddRange(LibraryPath.Select(iti => BuildPath(iti.ItemSpec)));
                // Search the input folders too, so ILRepack can find inputs it has not read yet.
                searchPath.AddRange(assemblies.Select(a => Path.GetDirectoryName(BuildPath(a))));
                repackOptions.SearchDirectories = searchPath.ToArray();

                // Attempt to merge assemblies.
                Log.LogMessage(MessageImportance.High, "Merging {0} assembl{1} to '{2}'",
                    InputAssemblies.Length, InputAssemblies.Length != 1 ? "ies" : "y", _outputFile);

                // Measure performance
                var stopWatch = new Stopwatch();
                stopWatch.Start();

                if (logger.Open(repackOptions.LogFile))
                {
                    repackOptions.Log = true;
                }

                var ilRepack = new ILRepacking.ILRepack(repackOptions, logger);
                ilRepack.Repack();

                stopWatch.Stop();

                Log.LogMessage(MessageImportance.High, "Merge succeeded in {0} s", stopWatch.Elapsed.TotalSeconds);
                logger.Close();

                return true;
            }
            catch (Exception e)
            {
                logger.Log(e);
                logger.Close();
                Log.LogErrorFromException(e);
                return false;
            }
        }

        /// <summary>
        ///     Splits the comma-separated AllowedDuplicateNamespaces option.
        /// </summary>
        /// <param name="value">The given options.</param>
        /// <returns>A collection of all allowed namespace duplicates.</returns>
        private static IEnumerable<string> ParseDuplicateNamespacesOption(string value)
        {
            return string.IsNullOrEmpty(value) ? Array.Empty<string>() : value.Split(',');
        }

        /// <summary>
        ///     Converts empty string to null.
        /// </summary>
        /// <param name="str">String to check for emptiness</param>
        /// <returns></returns>
        private static string ConvertEmptyToNull(string str)
        {
            return string.IsNullOrEmpty(str) ? null : str;
        }

        /// <summary>
        ///     Returns path respective to the current working directory.
        /// </summary>
        /// <param name="path">Relative path to current working directory</param>
        /// <returns></returns>
        private static string BuildPath(string path)
        {
            string workDir = Directory.GetCurrentDirectory();
            return string.IsNullOrEmpty(path) ? null : Path.Combine(workDir, path);
        }

        /// <summary>
        ///     Strips .dll or .exe extension from filePath if present.
        /// </summary>
        /// <param name="filePath">File path</param>
        /// <returns>File path without the extension.</returns>
        private static string StripExtension(string filePath)
        {
            if (filePath == null)
            {
                return null;
            }

            if (filePath.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || filePath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                filePath = filePath.Substring(0, filePath.Length - 4);
            }

            return filePath;
        }

        #endregion

        #region IDisposable

        public void Dispose()
        {
            // Remove temporary exclude file
            if (File.Exists(_excludeFileTmpPath))
            {
                File.Delete(_excludeFileTmpPath);
            }
        }

        #endregion
    }
}
