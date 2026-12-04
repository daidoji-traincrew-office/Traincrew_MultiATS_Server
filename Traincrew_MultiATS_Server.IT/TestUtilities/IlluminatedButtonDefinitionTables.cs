using Microsoft.EntityFrameworkCore;

namespace Traincrew_MultiATS_Server.IT.TestUtilities;

/// <summary>
/// TPTでは通常作れない子なし／両子を検証するためだけの平坦なマッピング。
/// 共有ITの既存接続・トランザクションを使い、DB作成・生SQL・運用取り込みは行わない。
/// </summary>
public sealed class IlluminatedButtonDefinitionTables(DbContextOptions<IlluminatedButtonDefinitionTables> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<SingleDefinitionRow>().ToTable("single_illuminated_button").HasKey(row => row.Name);
        modelBuilder.Entity<SingleDefinitionRow>().Property(row => row.Name).HasColumnName("name");
        modelBuilder.Entity<SplitDefinitionRow>().ToTable("split_illuminated_button").HasKey(row => row.Name);
        modelBuilder.Entity<SplitDefinitionRow>().Property(row => row.Name).HasColumnName("name");
    }

    public sealed class SingleDefinitionRow
    {
        public required string Name { get; init; }
    }

    public sealed class SplitDefinitionRow
    {
        public required string Name { get; init; }
    }
}
