
resource "aws_key_pair" "key_pair" {
  key_name   = "keys"
  public_key = file("keys.pub")

}

resource "aws_instance" "aws_ec2" {
  ami           = "ami-0e3c0368ae603fc18"
  instance_type = "t3.micro"
  key_name        = aws_key_pair.key_pair.key_name
   vpc_security_group_ids = [
    aws_security_group.aws_sg.id
  ]
  tags = {
    Name = "CI/CD Dev"
  }
}

resource "aws_default_vpc" "default" {
  tags = {
    Name = "Default VPC"
  }
}
resource "aws_security_group" "aws_sg" {
  name        = "aws_sq"
  description = "Allow TLS inbound traffic and all outbound traffic"
  vpc_id      = aws_default_vpc.default.id


}

# SSH Inbound Rule
resource "aws_vpc_security_group_ingress_rule" "ssh" {
  security_group_id = aws_security_group.aws_sg.id

  cidr_ipv4   = "0.0.0.0/0"
  from_port   = 22
  ip_protocol = "tcp"
  to_port     = 22
}

# HTTP Inbound Rule
resource "aws_vpc_security_group_ingress_rule" "http" {
  security_group_id = aws_security_group.aws_sg.id

  cidr_ipv4   = "0.0.0.0/0"
  from_port   = 80
  ip_protocol = "tcp"
  to_port     = 80
}

resource "aws_vpc_security_group_ingress_rule" "node" {
  security_group_id = aws_security_group.aws_sg.id

  cidr_ipv4   = "0.0.0.0/0"
  from_port   = 8080
  ip_protocol = "tcp"
  to_port     = 8080
}

# Allow outbound traffic
resource "aws_vpc_security_group_egress_rule" "outbound" {
  security_group_id = aws_security_group.aws_sg.id

  cidr_ipv4   = "0.0.0.0/0"
  ip_protocol = "-1"
}

