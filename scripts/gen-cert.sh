#!/bin/bash
# Generate a self-signed certificate for WinGate development
# Usage: ./gen-cert.sh

CERT_DIR="./certs"
mkdir -p "$CERT_DIR"

echo "🔐 Generating self-signed certificate for WinGate..."

openssl req -x509 -newkey rsa:4096 -keyout "$CERT_DIR/wingate.key" \
    -out "$CERT_DIR/wingate.crt" \
    -days 365 -nodes \
    -subj "/CN=localhost/O=WinGate/C=CN" \
    -addext "subjectAltName=DNS:localhost,DNS:wingate.local,IP:127.0.0.1"

# Export as PFX for .NET
openssl pkcs12 -export -out "$CERT_DIR/wingate.pfx" \
    -inkey "$CERT_DIR/wingate.key" \
    -in "$CERT_DIR/wingate.crt" \
    -passout pass:

echo ""
echo "✅ Certificates generated in $CERT_DIR/:"
echo "   wingate.crt  — Public certificate (import in browser)"
echo "   wingate.key  — Private key"
echo "   wingate.pfx  — PFX bundle for .NET Kestrel"
echo ""
echo "📋 To use HTTPS with Kestrel, set in appsettings.json:"
echo '  "Kestrel": {'
echo '    "Certificates": {'
echo '      "Default": {'
echo '        "Path": "certs/wingate.pfx",'
echo '        "Password": ""'
echo '      }'
echo '    },'
echo '    "HttpPort": "5000",'
echo '    "HttpsPort": "5443"'
echo '  }'
echo ""
echo "🌐 Browser: import certs/wingate.crt as a trusted root CA"
