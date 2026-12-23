// Finds the addresses that must not be left in the demo data, used by the verify command of export-demo-data.mjs

// An e-mail address and an IPv4 address (a longer dotted number is no address)
const emailPattern = /[\w.+-]+@[\w-]+\.[\w.]+/g;
const ipv4Pattern = /(?<!\d|\d\.)(?:\d{1,3}\.){3}\d{1,3}(?!\.?\d)/g;
const allowedAddresses = ['127.0.0.1', '0.0.0.0'];

// Finds the e-mail addresses and the IPv4 addresses of a text, except the local ones
export function findAddresses(content)
{
  const emails = [...content.matchAll(emailPattern)].map(match => ({ kind: 'e-mail address', value: match[0] }));

  const addresses = [...content.matchAll(ipv4Pattern)].filter(match => match[0].split('.').every(part => Number(part) <= 255) && allowedAddresses.includes(match[0]) === false)
                                                      .map(match => ({ kind: 'IPv4 address', value: match[0] }));

  return [...emails, ...addresses];
}
