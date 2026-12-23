// Finds the e-mail, IPv4 and IPv6 addresses of a text, except the local ones
export function findAddresses(content: string): Array<{ kind: string; value: string }>;
