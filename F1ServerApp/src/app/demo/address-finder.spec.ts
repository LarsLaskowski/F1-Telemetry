import { findAddresses } from '../../../demo/address-finder.mjs';

type Finding = ReturnType<typeof findAddresses>[number];

function email(value: string): Finding
{
  return { kind: 'e-mail address', value };
}

function ipv4(value: string): Finding
{
  return { kind: 'IPv4 address', value };
}

function ipv6(value: string): Finding
{
  return { kind: 'IPv6 address', value };
}

// The IPv4 part of an embedded address is found as well, so only the IPv6 findings are compared
function ipv6FindingsOf(content: string): Array<Finding>
{
  return findAddresses(content).filter(finding => finding.kind === 'IPv6 address');
}

describe('Address finder of the demo data', () =>
{
  it('AC1: finds e-mail addresses with Unicode letters', () =>
  {
    const decomposed = 'a@bücher.de'.normalize('NFD');
    const addresses = ['a@bücher.de', 'jörg@example.de', decomposed, 'a@b.xn--p1ai'];

    const findings = addresses.map(address => findAddresses(`"mail": "${address}"`));

    expect(decomposed, 'The decomposed input differs from the composed one').not.toBe('a@bücher.de'.normalize('NFC'));
    expect(findings, 'Every address is found whole as an e-mail address').toEqual(addresses.map(address => [email(address)]));
  });

  it('AC2: finds ASCII e-mail addresses and IPv4 addresses as before', () =>
  {
    const findings = findAddresses('"mail": "max.kane+f1@mail.example.com", "host": "192.168.0.1"');

    expect(findings, 'An ASCII e-mail address and an IPv4 address keep their kind and value')
      .toEqual([email('max.kane+f1@mail.example.com'), ipv4('192.168.0.1')]);
  });

  it('AC2: allows the local IPv4 addresses and other dotted numbers', () =>
  {
    const inputs = ['127.0.0.1', '0.0.0.0', '1.2.3.4.5', '999.1.1.1'];

    const findings = inputs.map(input => findAddresses(`"host": "${input}"`));

    expect(findings, `Nothing is reported for ${inputs.join(', ')}`).toEqual(inputs.map(() => []));
  });

  it('AC3: finds IPv6 addresses', () =>
  {
    const cases = [
      ['fe80::1', 'fe80::1'],
      ['2001:db8::42', '2001:db8::42'],
      ['FE80::ABCD', 'FE80::ABCD'],
      ['2001:db8:0:0:0:0:0:42', '2001:db8:0:0:0:0:0:42'],
      ['::ffff:192.168.0.1', '::ffff:192.168.0.1'],
      ['0:0:0:0:0:ffff:192.168.0.1', '0:0:0:0:0:ffff:192.168.0.1'],
      ['[2001:db8::1]:4812', '2001:db8::1'],
      ['fe80::1%eth0', 'fe80::1'],
      ['ip:fe80::1', 'fe80::1'],
      ['at fe80::1.', 'fe80::1'],
      ['fe80::1: timeout', 'fe80::1']
    ];

    const findings = cases.map(([input]) => ({ input, found: ipv6FindingsOf(`"message": "${input}"`) }));

    expect(findings, 'Every IPv6 literal is found with exactly the literal as value')
      .toEqual(cases.map(([input, literal]) => ({ input, found: [ipv6(literal)] })));
  });

  it('AC3: finds an IPv6 address after a JSON escape', () =>
  {
    const content = JSON.stringify({ message: 'refused by\nfe80::1' });

    const findings = findAddresses(content);

    expect(content, 'The line break stands as a backslash and n directly before the address').toContain('\\nfe80::1');
    expect(findings, 'The letter of the escape does not hide the address').toEqual([ipv6('fe80::1')]);
  });

  it('AC4: allows only the short local IPv6 addresses', () =>
  {
    const inputs = ['::1', '::', '0:0:0:0:0:0:0:1'];

    const findings = inputs.map(input => findAddresses(`"host": "${input}"`));

    expect(findings, 'Only the long spelling of the local address is reported').toEqual([[], [], [ipv6('0:0:0:0:0:0:0:1')]]);
  });

  it('AC5: ignores text that is no IPv6 address', () =>
  {
    const inputs = ['00:01:23', '1:23.456', '2026-12-23T11:37:00', '00:11:22:33:44:55', 'std::dead', 'a::bob', 'fe80::12345', '1:2:3:4:5:6:7::8:9', 'fe80::999.1.1.1'];

    const findings = inputs.map(input => ({ input, found: findAddresses(`"value": "${input}"`) }));

    expect(findings, 'Malformed addresses, times, a MAC address and words with colons are not reported').toEqual(inputs.map(input => ({ input, found: [] })));
  });
});
