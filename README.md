# ILRepack.Lib.MSBuild.Task

MSBuild task for [ILRepack](https://github.com/gluck/il-repack), which is an open-source alternative to ILMerge.

## Install via NuGet [![NuGet](https://img.shields.io/nuget/v/ILRepack.Lib.MSBuild.Task.svg)](https://www.nuget.org/packages/ILRepack.Lib.MSBuild.Task/) [![NuGet](https://img.shields.io/nuget/dt/ILRepack.Lib.MSBuild.Task.svg)](https://www.nuget.org/packages/ILRepack.Lib.MSBuild.Task/)

      Install-Package ILRepack.Lib.MSBuild.Task

## Supported build tools

* MSBuild

## Usage

You need to install the NuGet package to merge all your project dependencies. By default, the merge only runs for build
configurations whose name contains `Release`, so nothing is merged in `Debug` builds. To customize the process, create a
file named `ILRepack.targets` in your project folder, as shown below. It replaces the default target.

### Example "ILRepack.targets"

```xml
<?xml version="1.0" encoding="utf-8" ?>
<Project xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
    <!-- ILRepack -->
    <Target Name="ILRepacker" AfterTargets="Build" Condition="'$(Configuration)' == 'Release' and '$(IsCrossTargetingBuild)' != 'true'">
        <ItemGroup>
            <!-- Your own assembly comes first, because its types stay public when Internalize is true -->
            <InputAssemblies Include="$(OutputPath)\$(AssemblyName).dll" />
            <InputAssemblies Include="$(OutputPath)\ExampleAssemblyToMerge1.dll" />
            <InputAssemblies Include="$(OutputPath)\ExampleAssemblyToMerge2.dll" />
            <InputAssemblies Include="$(OutputPath)\ExampleAssemblyToMerge3.dll" />
        </ItemGroup>
    
        <ItemGroup>
            <!-- An assembly name, or a regular expression that matches full type names -->
            <DoNotInternalizeAssemblies Include="ExampleAssemblyToMerge3" />
        </ItemGroup>
    
        <ILRepack
            Parallel="true"
            Internalize="true"
            InternalizeExclude="@(DoNotInternalizeAssemblies)"
            InputAssemblies="@(InputAssemblies)"
            TargetKind="Dll"
            OutputFile="$(OutputPath)\$(AssemblyName).dll"
        />
    </Target>
    <!-- /ILRepack -->
</Project>
```

### Failed to resolve assembly

ILRepack needs to read the assemblies that your inputs reference, even the ones that are not merged. It searches the
folders of the input assemblies, and the default target also searches the folders of all the project's references and
NuGet packages. If you use a custom targets file and a reference is not copied to the output directory, add the
following inside your target:

```xml
<ItemGroup>
    <!-- Search the output directory first, so ILRepack reads the inputs and not other copies of them. -->
    <LibraryPath Include="$(OutputPath)" />
    <!-- Search the framework folders next, because other folders may hold their own copies of framework assemblies. -->
    <LibraryPath Include="%(ReferencePathWithRefAssemblies.RelativeDir)"
                 Condition="'%(ReferencePathWithRefAssemblies.FrameworkFile)' == 'true'
                            or '%(ReferencePathWithRefAssemblies.FrameworkReferenceName)' != ''
                            or '%(ReferencePathWithRefAssemblies.NuGetPackageId)' == 'NETStandard.Library'
                            or '%(ReferencePathWithRefAssemblies.ResolvedFrom)' == 'ImplicitlyExpandDesignTimeFacades'" />
    <LibraryPath Include="%(ReferencePathWithRefAssemblies.RelativeDir)" />
    <!-- Search the package folders too, because packages needed only at runtime are not in the references. -->
    <LibraryPath Include="%(RuntimeCopyLocalItems.RelativeDir)" />
</ItemGroup>
```

Then add `LibraryPath="@(LibraryPath)"` to the `ILRepack` task in the same target, so it searches these folders.

### NuGet packages are not merged into a class library

The .NET SDK does not copy the assemblies of NuGet packages to the output directory of a .NET (Core) or .NET Standard
class library, so they are not merged. The default target logs the warning `ILREPACK001` when this happens. To merge
them, add the following to your project file:

```xml
<PropertyGroup>
    <CopyLocalLockFileAssemblies>true</CopyLocalLockFileAssemblies>
</PropertyGroup>
```

If other projects use the library, through a NuGet package or a project reference, also add `PrivateAssets="all"` to the
packages you merge. Otherwise, those projects get the packages too, and with them the same types twice:

```xml
<PackageReference Include="Newtonsoft.Json" Version="13.0.3" PrivateAssets="all" />
```

The default target keeps the merged types public, so those projects can still fail to compile when the same types also
exist elsewhere, such as in the framework. To avoid this, create an `ILRepack.targets` file as shown above, with your
library's own assembly first in `InputAssemblies` and `Internalize="true"`.

If you leave the packages out on purpose, add `ILREPACK001` to `NoWarn` instead.

## Configuration

You need to create the `ILRepack.Config.props` file in your project folder to configure the behavior of
ILRepack.Lib.MSBuild.Task.

```xml
<?xml version="1.0" encoding="utf-8" ?>
<Project xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
  <PropertyGroup>
  </PropertyGroup>
</Project>
```

You can specify the following options inside the `<PropertyGroup>` element to configure the behavior of the ILRepack
task.

### Specify your custom Targets file path

If you don't want to add an `ILRepack.targets` file to your project folder, then you can specify your custom targets
file path as shown below.

```xml
<ILRepackTargetsFile>$(SolutionDir)ILRepack.targets</ILRepackTargetsFile>
```

### Specify the Key File to use for signing

You can specify the path of the SNK file you want to use for signing your assembly as shown below. This configuration
option only applies if you are using the default targets file provided in the NuGet package.

```xml
<KeyFile>$(ProjectDir)ILRepack.snk</KeyFile>
```

If you don't set it and your project has `SignAssembly` set to `true`, the merged assembly is signed with your project's
own SNK file. If your project uses delay signing, public signing or a PFX file, the merged assembly is not signed. To
sign it, set `KeyFile` to an SNK file that holds the full key pair. A PFX file or a public key does not work here.

### Specify whether to clear the directory after merging

The default targets file deletes the copied dependencies from the output directory after merging. To keep them, set
`ClearOutputDirectory` to `False` as shown below.

```xml
<ClearOutputDirectory>False</ClearOutputDirectory>
```

## Task options

| Option                         | Description                                                                                                                                                |
|--------------------------------|------------------------------------------------------------------------------------------------------------------------------------------------------------|
| AllowDuplicateResources        | Allows duplicating resources in the output assembly.                                                                                                       |
| AllowMultiple                  | Allows multiple attributes (if type allows).                                                                                                               |
| AllowedDuplicateNamespaces     | Namespaces whose types may exist in more than one input assembly, including sub-namespaces. Separate them with commas, without spaces.                     |
| AttributeFile                  | Take assembly attributes from the given assembly file.                                                                                                     |
| CopyAttributes                 | Copy assembly attributes.                                                                                                                                  |
| DebugInfo                      | Enable/disable symbol file generation.                                                                                                                     |
| DelaySign                      | Set the key file, but don't sign the assembly.                                                                                                             |
| ExcludeInternalizeSerializable | Do not internalize types marked as Serializable.                                                                                                           |
| InputAssemblies                | List of assemblies that will be merged.                                                                                                                    |
| Internalize                    | Makes all types internal, except those in the first input assembly and the types its public API uses.                                                      |
| InternalizeAssembly            | Internalize only specific assemblies (list of assembly names without path or extension).                                                                   |
| InternalizeExclude             | Assembly names, or regular expressions that match full type names, to keep from being internalized. Ignored if Internalize is false.                       |
| KeyContainer                   | Specifies a key container to use.                                                                                                                          |
| KeyFile                        | Specifies a key file to sign the output assembly.                                                                                                          |
| LibraryPath                    | List of paths to use as "include directories" when attempting to merge assemblies.                                                                         |
| LineIndexation                 | Stores file:line debug information as type/method attributes (requires PDB).                                                                               |
| LogFile                        | Specifies a log file to output log information.                                                                                                            |
| MergeIlLinkerFiles             | Merge IL Linker file XML resources from Microsoft assemblies (optional). Same-named XML resources ('ILLink.*.xml') will be combined during merging.        |
| NoRepackRes                    | Does not add the embedded resource 'ILRepack.List' with all merged assembly names.                                                                         |
| OutputFile                     | Output name for the merged assembly.                                                                                                                       |
| Parallel                       | Use as many CPUs as possible to merge the assemblies.                                                                                                      |
| PauseBeforeExit                | Pause execution once completed (good for debugging).                                                                                                       |
| RenameInternalized             | Rename all internalized types (to be used when Internalize is enabled).                                                                                    |
| RepackDropAttribute            | Name of an attribute (optional). Members in input assemblies marked with this attribute will be dropped during merging.                                    |
| TargetKind                     | Target assembly kind (Exe\|Dll\|WinExe\|SameAsPrimaryAssembly)                                                                                             |
| TargetPlatformDirectory        | Path of the directory where the target platform is located.                                                                                                |
| TargetPlatformVersion          | Target platform (v1, v1.1, v2, v4 supported).                                                                                                              |
| Union                          | Merges types with identical names into one.                                                                                                                |
| Verbose                        | Logs more details about the merge to the console, and to LogFile if it is set.                                                                             |
| Wildcards                      | Allows (and resolves) file wildcards (e.g., `*.dll`) in input assemblies.                                                                                  |
| XmlDocumentation               | Merge assembly XML documentation.                                                                                                                          |
| ZeroPeKind                     | Allows assemblies with Zero PeKind (but obviously only IL will get merged).                                                                                |
