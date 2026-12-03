using System.Xml.Linq;
using OpsDesk.Api.Endpoints;

namespace OpsDesk.Tests.Unit;

public class VersionInfoTests
{
    [Fact]
    public void Separa_versao_e_commit()
    {
        var info = VersionEndpoints.Parse("2.1.0+29efcd3a25d5c609c065283ac3747c9a10244f3f", "0.0.0");

        Assert.Equal("2.1.0", info.Version);
        Assert.Equal("29efcd3a25d5c609c065283ac3747c9a10244f3f", info.Commit);
    }

    [Theory]
    [InlineData("2.1.0")]
    [InlineData("2.1.0+")]
    public void Sem_commit_fica_nulo(string informational)
    {
        var info = VersionEndpoints.Parse(informational, "0.0.0");

        Assert.Equal("2.1.0", info.Version);
        Assert.Null(info.Commit);
    }

    [Fact]
    public void Sem_informational_usa_a_versao_do_assembly()
    {
        Assert.Equal(new VersionInfo("2.1.0", null), VersionEndpoints.Parse(null, "2.1.0"));
    }

    /// <summary>
    /// A versão que a API responde é a do Directory.Build.props, que o release-please
    /// atualiza. Se alguém fixar outra versão num csproj, a API passaria a mentir.
    /// </summary>
    [Fact]
    public void A_api_responde_a_versao_do_directory_build_props()
    {
        var props = XDocument.Load(FindProps());
        var expected = props.Descendants("Version").Single().Value.Trim();

        Assert.Equal(expected, VersionEndpoints.Current.Version);
    }

    private static string FindProps()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "Directory.Build.props");

            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new FileNotFoundException("Directory.Build.props não encontrado acima da pasta dos testes.");
    }
}
