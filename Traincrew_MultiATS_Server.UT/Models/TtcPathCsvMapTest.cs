using System.ComponentModel;
using System.Globalization;
using CsvHelper;
using CsvHelper.Configuration;
using Traincrew_MultiATS_Server.Models;

namespace Traincrew_MultiATS_Server.UT.Models;

public class TtcPathCsvMapTest
{
    private const string BaseHeader =
        "名称,対象駅,元番線,先番線,種類,対応進路①,対応進路②,対応進路③,順序断定回路数,"
        + "接近判定1,接近判定2,接近判定3,接近判定4,接近判定5,接近判定6,接近判定7,接近判定8,"
        + "接近判定9,接近判定10,接近判定11,接近判定12,接近判定13,接近判定14,接近判定15,"
        + "近接前対応①,近接前対応②,近接前対応③,近接前対応④,近接前対応⑤";

    private const string BaseRow =
        "TH76_1_up,TH76,1,up,場内,TH76_1R,なし,なし,1,TH76_5LAT,なし,なし,なし,なし,なし,なし,なし,なし,なし,なし,なし,なし,なし,なし,"
        + "なし,なし,なし,なし,なし";

    // BaseCsvLoader と同じ設定で読む
    private static List<TtcPathCsv> Read(params string[] lines)
    {
        var text = string.Join("\n", lines);
        using var reader = new StringReader(text);
        using var csv = new CsvReader(reader, new CsvConfiguration(CultureInfo.InvariantCulture)
        {
            HasHeaderRecord = true
        });
        csv.Context.RegisterClassMap<TtcPathCsvMap>();
        return csv.GetRecords<TtcPathCsv>().ToList();
    }

    [Fact]
    [DisplayName("第一接近窓の列がある場合、値が読めること")]
    public void ShouldReadFirstApproachWindow()
    {
        var records = Read(BaseHeader + ",第一接近窓", BaseRow + ",TH76_TTC_Down1");

        var record = Assert.Single(records);
        Assert.Equal("TH76_1_up", record.Name);
        Assert.Equal("TH76_TTC_Down1", record.FirstApproachWindow);
    }

    [Fact]
    [DisplayName("第一接近窓の列が無い場合、nullになること")]
    public void ShouldReadNullFirstApproachWindow_WhenColumnIsMissing()
    {
        var records = Read(BaseHeader, BaseRow);

        var record = Assert.Single(records);
        Assert.Equal(["TH76_1R"], record.TargetRoutes);
        Assert.Null(record.FirstApproachWindow);
    }

    [Fact]
    [DisplayName("第一接近窓が空欄の場合、nullになること")]
    public void ShouldReadNullFirstApproachWindow_WhenCellIsEmpty()
    {
        var records = Read(BaseHeader + ",第一接近窓", BaseRow + ",");

        Assert.Null(Assert.Single(records).FirstApproachWindow);
    }

    [Fact]
    [DisplayName("第一接近窓が「なし」の場合、nullになること")]
    public void ShouldReadNullFirstApproachWindow_WhenCellIsNashi()
    {
        var records = Read(BaseHeader + ",第一接近窓", BaseRow + ",なし");

        Assert.Null(Assert.Single(records).FirstApproachWindow);
    }
}
