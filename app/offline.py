import json, zipfile
from pathlib import Path

root = Path("C:/Program Files/dotnet")
feed = Path(__file__).parent / "obj" / "feed"
feed.mkdir(parents=True, exist_ok=True)
version = "8.0.18"
for framework in ["Microsoft.NETCore.App", "Microsoft.WindowsDesktop.App", "Microsoft.AspNetCore.App"]:
    folder = root / "shared" / framework / version
    deps = json.loads((folder / (framework + ".deps.json")).read_text("utf-8-sig"))
    name = framework + ".Runtime.win-x64"
    group = next(iter(deps["targets"][deps["runtimeTarget"]["name"]].values()))
    with zipfile.ZipFile(feed / f"{name}.{version}.nupkg","w") as pkg:
        pkg.writestr(name+".nuspec",f"<package><metadata><id>{name}</id><version>{version}</version><authors>Local</authors><description>Local SDK runtime</description><packageTypes><packageType name='DotnetPlatform'/></packageTypes></metadata></package>")
        files = []
        for kind,sub,typ in [("runtime","lib/net8.0","Managed"),("native","native","Native")]:
            for file in group.get(kind,{}):
                source = folder / file
                if not source.exists(): continue
                path = "runtimes/win-x64/"+sub+"/"+file
                pkg.write(source,path)
                drop = ' DropFromSingleFile="true"' if file == "hostpolicy.dll" else ""
                files.append(f'<File Path="{path}" Type="{typ}"{drop}/>')
        print(name,len(files))
        pkg.writestr("data/RuntimeList.xml","<FileList>"+"".join(files)+"</FileList>")
