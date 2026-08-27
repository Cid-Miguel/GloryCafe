using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GloryCafe.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Maps PostgreSQL's <c>xmin</c> as the concurrency token for products
    /// (GC-007 · C2). <b>Deliberately empty.</b>
    ///
    /// The scaffold generated <c>AddColumn&lt;uint&gt;(name: "xmin")</c>,
    /// which cannot work: <c>xmin</c> is a system column that already
    /// exists on every PostgreSQL table. Measured against the real
    /// database rather than assumed:
    ///
    /// <code>
    /// ALTER TABLE probe ADD COLUMN xmin xid;
    /// ERROR:  column name "xmin" conflicts with a system column name
    /// </code>
    ///
    /// Left as generated it would have failed inside
    /// <c>release_command</c> and aborted the deploy — the safe direction,
    /// but still a broken deployment discovered at the worst moment.
    ///
    /// There is nothing to do to the schema. The column exists, the
    /// database bumps it on every UPDATE, and all that changed is that the
    /// model now reads it. The migration still has to exist so that the
    /// model snapshot moves forward and the CI gate
    /// (<c>has-pending-model-changes</c>) stays green.
    /// </summary>
    public partial class AddProductConcurrencyToken : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Intentionally empty — see the summary above.
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Nothing was added, so there is nothing to remove.
        }
    }
}
