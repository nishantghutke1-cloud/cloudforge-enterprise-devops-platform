using System.ComponentModel.DataAnnotations;

namespace OrderManagement.API.DTOs;

public class UpdateOrderStatusDto
{
    [Required]
    public string Status { get; set; } = string.Empty;
}
