using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text;

namespace SEP490_SPORTNEXUS_BE.Repositories.Entities.Facilities
{
    public class Ward
    {
        [Key]
        [MaxLength(10)]
        public string Code { get; set; } = null!;

        [Required]
        [MaxLength(10)]
        public string ProvinceCode { get; set; } = null!;

        [Required]
        [MaxLength(100)]
        public string Name { get; set; } = null!;

        [ForeignKey(nameof(ProvinceCode))]
        public Province Province { get; set; } = null!;
    }
}
